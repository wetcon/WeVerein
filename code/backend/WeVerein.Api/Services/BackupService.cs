using System.Globalization;
using System.IO.Compression;
using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using FileShare = System.IO.FileShare;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet lokale Sicherungen aus SQLite-Datenbank und Dateiablage anhand der appsettings-Konfiguration.</summary>
public interface IBackupService
{
    /// <summary>Listet Sicherungsläufe absteigend nach Startzeit.</summary>
    Task<IReadOnlyList<BackupRunResponse>> ListRunsAsync(CancellationToken cancellationToken);
    /// <summary>Liefert einen einzelnen Sicherungslauf.</summary>
    Task<BackupRunResponse?> GetRunAsync(Guid backupRunId, CancellationToken cancellationToken);
    /// <summary>Führt einen Sicherungslauf gemäß der appsettings-Konfiguration aus.</summary>
    Task<BackupRunResponse?> RunBackupAsync(CancellationToken cancellationToken);
    /// <summary>Verarbeitet fällige planmäßige Sicherungen gemäß der appsettings-Konfiguration.</summary>
    Task ProcessScheduledAsync(CancellationToken cancellationToken);
}

/// <summary>Implementiert die lokale, unverschlüsselte Datensicherung als ZIP-Archiv aus SQLite-Datenbank und Dateiablage.</summary>
public sealed class BackupService(
    WeVereinDbContext db,
    IOptions<BackupSettings> settings,
    IBackupFileSystem fileSystem,
    IFileContentStore contents,
    IEmailSender emailSender,
    ILogger<BackupService> logger) : IBackupService
{
    private static readonly SemaphoreSlim OperationLock = new(1, 1);
    private const string StatusRunning = "Running";
    private const string StatusSucceeded = "Succeeded";
    private const string StatusFailed = "Failed";
    private const int MaximumScheduleMinutes = 525600;
    private const int MaximumRetentionDays = 36500;
    private const int BufferSize = 81920;
    private const string FileEntryFolder = "Dateiablage";

    /// <summary>Listet Sicherungsläufe absteigend nach Startzeit.</summary>
    public async Task<IReadOnlyList<BackupRunResponse>> ListRunsAsync(CancellationToken cancellationToken) =>
        (await db.BackupRuns.AsNoTracking().OrderByDescending(item => item.StartedAt)
            .ThenByDescending(item => item.BackupRunId).Take(200).ToListAsync(cancellationToken))
        .Select(ToRunResponse).ToArray();

    /// <summary>Liefert einen einzelnen Sicherungslauf.</summary>
    public async Task<BackupRunResponse?> GetRunAsync(Guid backupRunId, CancellationToken cancellationToken)
    {
        var run = await db.BackupRuns.AsNoTracking().SingleOrDefaultAsync(
            item => item.BackupRunId == backupRunId, cancellationToken);
        return run is null ? null : ToRunResponse(run);
    }

    /// <summary>Führt einen Sicherungslauf aus und speichert Artefakt, Prüfsumme und Ergebnis.</summary>
    public async Task<BackupRunResponse?> RunBackupAsync(CancellationToken cancellationToken)
    {
        await OperationLock.WaitAsync(cancellationToken);
        try
        {
            var config = settings.Value;
            if (!config.Enabled) return null;
            var reference = NormalizeDatabaseReference(config.DatabaseReference);
            var run = new BackupRun
            {
                BackupRunId = Guid.NewGuid(),
                DatabaseReference = reference,
                StartedAt = DateTimeOffset.UtcNow,
                Status = StatusRunning
            };
            db.BackupRuns.Add(run);
            AddOperationAudit(db, "BackupStarted", "BackupRun", run.BackupRunId, "Betriebsverantwortung",
                reference, $"Sicherung gestartet für {reference}.");
            await db.SaveChangesAsync(cancellationToken);
            string? tempPath = null;
            string? finalPath = null;
            string? snapshotPath = null;
            try
            {
                ValidateSettingsForRun(config);
                var databasePath = ResolveDatabasePath();
                var targetPath = ValidateTargetPath(config.TargetPath, databasePath);
                var freeBefore = TryGetFreeSpace(targetPath);
                var baseName = $"weverein-{SanitizeFileName(reference)}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
                finalPath = Path.Combine(targetPath, baseName + ".zip");
                tempPath = finalPath + ".tmp";
                snapshotPath = Path.Combine(targetPath, baseName + ".db.tmp");
                await CopyDatabaseAsync(databasePath, snapshotPath, cancellationToken);
                var storageKeys = await ReadStoredFileKeysAsync(snapshotPath, cancellationToken);
                await WriteArchiveAsync(tempPath, snapshotPath, Path.GetFileName(databasePath), storageKeys, cancellationToken);
                var checksum = await ComputeChecksumAsync(tempPath, cancellationToken);
                var sizeBytes = new FileInfo(tempPath).Length;
                File.Move(tempPath, finalPath, overwrite: false);
                tempPath = null;
                var completedAt = DateTimeOffset.UtcNow;
                var freeAfter = TryGetFreeSpace(targetPath) ?? freeBefore;
                var lowSpace = freeAfter is { } available && config.FreeSpaceWarningBytes > 0 &&
                    available < config.FreeSpaceWarningBytes;
                run.CompletedAt = completedAt;
                run.Status = StatusSucceeded;
                run.StorageReference = finalPath;
                run.Checksum = checksum;
                run.SizeBytes = sizeBytes;
                run.RetainUntil = completedAt.AddDays(config.RetentionPeriod);
                run.FreeSpaceBytes = freeAfter;
                run.LowDiskSpaceWarning = lowSpace;
                run.FailureReason = null;
                AddOperationAudit(db, "BackupCompleted", "BackupRun", run.BackupRunId, "Betriebsverantwortung",
                    reference, $"Sicherung erstellt: {finalPath}; Prüfsumme {checksum}.");
                await db.SaveChangesAsync(cancellationToken);
                if (config.NotifyOnSuccess)
                {
                    await NotifyAsync(config, $"Sicherung erfolgreich: {reference}",
                        $"Die Sicherung für {reference} wurde erfolgreich erstellt.\r\n" +
                        $"Datei: {finalPath}\r\nGröße: {FormatBytes(sizeBytes)}\r\n" +
                        $"Prüfsumme (SHA-256): {checksum}\r\nAbgeschlossen: {completedAt:O}",
                        cancellationToken);
                }
                if (lowSpace)
                {
                    await NotifyAsync(config, $"Warnung: Wenig freier Speicher für Sicherung {reference}",
                        $"Der freie Speicher im Zielordner {config.TargetPath} liegt unterhalb der Warnschwelle " +
                        $"({FormatBytes(config.FreeSpaceWarningBytes)}). Verfügbar: {(freeAfter is { } free ? FormatBytes(free) : "unbekannt")}.",
                        cancellationToken);
                }
                return ToRunResponse(run);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                TryDelete(tempPath);
                if (finalPath is not null) TryDelete(finalPath);
                run.CompletedAt = DateTimeOffset.UtcNow;
                run.Status = StatusFailed;
                run.FailureReason = Truncate(exception.Message, 1000);
                AddOperationAudit(db, "BackupFailed", "BackupRun", run.BackupRunId, "Betriebsverantwortung",
                    reference, $"Sicherung fehlgeschlagen: {run.FailureReason}");
                await db.SaveChangesAsync(cancellationToken);
                await NotifyAsync(config, $"Sicherung fehlgeschlagen: {reference}",
                    $"Der Sicherungslauf für {reference} ist fehlgeschlagen.\r\nUrsache: {run.FailureReason}",
                    cancellationToken);
                return ToRunResponse(run);
            }
            finally
            {
                TryDelete(tempPath);
                if (snapshotPath is not null)
                {
                    TryDelete(snapshotPath);
                    TryDelete(snapshotPath + "-wal");
                    TryDelete(snapshotPath + "-shm");
                }
            }
        }
        finally
        {
            OperationLock.Release();
        }
    }

    /// <summary>Verarbeitet fällige planmäßige Sicherungen gemäß appsettings.</summary>
    public async Task ProcessScheduledAsync(CancellationToken cancellationToken)
    {
        var config = settings.Value;
        if (!config.Enabled) return;
        if (config.Schedule is < 1 or > MaximumScheduleMinutes)
        {
            logger.LogWarning("Der konfigurierte Sicherungszyklus liegt außerhalb des zulässigen Bereichs.");
            return;
        }
        var reference = NormalizeDatabaseReference(config.DatabaseReference);
        var now = DateTimeOffset.UtcNow;
        var latestRun = await db.BackupRuns.AsNoTracking()
            .Where(item => item.DatabaseReference == reference)
            .OrderByDescending(item => item.StartedAt).FirstOrDefaultAsync(cancellationToken);
        if (latestRun is null || latestRun.StartedAt.AddMinutes(config.Schedule) <= now)
            await RunBackupAsync(cancellationToken);
    }

    /// <summary>Validiert die appsettings-Werte für einen Sicherungslauf.</summary>
    private static void ValidateSettingsForRun(BackupSettings config)
    {
        try
        {
            DeploymentConfigurationValidator.ValidateBackupSettings(config);
        }
        catch (InvalidOperationException exception)
        {
            throw new ArgumentException(exception.Message);
        }
    }

    /// <summary>Liefert die Datei der konfigurierten SQLite-Datenbank.</summary>
    private string ResolveDatabasePath()
    {
        var connectionString = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Die Datenbankverbindung ist nicht konfiguriert.");
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.DataSource) || builder.DataSource == ":memory:" ||
            builder.Mode == SqliteOpenMode.Memory)
            throw new InvalidOperationException("Die Datensicherung benötigt eine dateibasierte SQLite-Datenbank.");
        return Path.GetFullPath(builder.DataSource);
    }

    /// <summary>Prüft Zielpfad, Existenz, Schreibrecht und abweichenden Datenträger.</summary>
    private string ValidateTargetPath(string? targetPath, string databasePath)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            throw new ArgumentException("Der Zielordner ist erforderlich.");
        var trimmed = targetPath.Trim();
        if (trimmed.Length > 1000) throw new ArgumentException("Der Zielordner darf höchstens 1.000 Zeichen lang sein.");
        if (!Path.IsPathFullyQualified(trimmed))
            throw new ArgumentException("Der Zielordner muss als absoluter Pfad angegeben werden.");
        var fullTarget = Path.GetFullPath(trimmed);
        if (!fileSystem.DirectoryExists(fullTarget))
            throw new ArgumentException("Der Zielordner existiert nicht.");
        if (!fileSystem.IsDirectoryWritable(fullTarget))
            throw new ArgumentException("Der Zielordner ist nicht beschreibbar.");
        var databaseDirectory = Path.GetDirectoryName(databasePath) ?? databasePath;
        var databaseVolume = fileSystem.GetVolumeIdentifier(databaseDirectory);
        var targetVolume = fileSystem.GetVolumeIdentifier(fullTarget);
        if (string.Equals(databaseVolume, targetVolume, StringComparison.OrdinalIgnoreCase))
            logger.LogWarning("Der Sicherungszielordner liegt auf demselben Datenträger wie die Datenbank. Bei Verlust des Datenträgers gehen Datenbank und Sicherung gemeinsam verloren.");
        return fullTarget;
    }

    /// <summary>Kopiert die Datenbank konsistent über die SQLite-Online-Backup-Schnittstelle.</summary>
    private static async Task CopyDatabaseAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        TryDelete(destinationPath);
        var sourceBuilder = new SqliteConnectionStringBuilder { DataSource = sourcePath, ForeignKeys = true, Pooling = false };
        var destinationBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false
        };
        await using var source = new SqliteConnection(sourceBuilder.ToString());
        await using var destination = new SqliteConnection(destinationBuilder.ToString());
        await source.OpenAsync(cancellationToken);
        await destination.OpenAsync(cancellationToken);
        await Task.Run(() => source.BackupDatabase(destination), cancellationToken);
    }

    /// <summary>Liest aus dem Datenbank-Snapshot alle Speicherschlüssel der Dateien, deren Inhalt in der Dateiablage liegt.</summary>
    private static async Task<IReadOnlyList<string>> ReadStoredFileKeysAsync(string snapshotPath, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = snapshotPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT StorageKey FROM FileEntries WHERE ContentSha256 IS NOT NULL";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var keys = new List<string>();
        while (await reader.ReadAsync(cancellationToken)) keys.Add(reader.GetString(0));
        return keys;
    }

    /// <summary>Schreibt den Snapshot unter dem Dateinamen der Quelldatenbank und die Dateiablage in ihrer Ordnerstruktur ins ZIP-Archiv.</summary>
    private async Task WriteArchiveAsync(
        string archivePath, string snapshotPath, string databaseFileName,
        IReadOnlyList<string> storageKeys, CancellationToken cancellationToken)
    {
        await using var output = new FileStream(archivePath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            BufferSize, FileOptions.Asynchronous);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create);
        await AddArchiveEntryAsync(archive, snapshotPath, databaseFileName, cancellationToken);
        foreach (var storageKey in storageKeys)
        {
            var path = contents.PathFor(storageKey);
            if (!File.Exists(path))
                throw new InvalidOperationException(
                    $"Die Datei {storageKey} fehlt in der Dateiablage. Der Sicherungslauf wurde abgebrochen; eine erneute Ausführung behebt den Fehler, wenn die Datei zwischenzeitlich gelöscht wurde.");
            await AddArchiveEntryAsync(archive, path, $"{FileEntryFolder}/{storageKey[..2]}/{storageKey}", cancellationToken);
        }
    }

    /// <summary>Kopiert eine Datei komprimiert als Eintrag ins Archiv, ohne sie vollständig in den Speicher zu laden.</summary>
    private static async Task AddArchiveEntryAsync(
        ZipArchive archive, string sourcePath, string entryName, CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        await using var target = entry.Open();
        await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await source.CopyToAsync(target, cancellationToken);
    }

    /// <summary>Berechnet die SHA-256-Prüfsumme einer Sicherungsdatei.</summary>
    private static async Task<string> ComputeChecksumAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash);
    }

    /// <summary>Sendet eine betriebliche Fehler- oder Warnmeldung, ohne den laufenden Vorgang zu gefährden.</summary>
    private async Task NotifyAsync(BackupSettings config, string subject, string body, CancellationToken cancellationToken)
    {
        var recipient = ResolveNotificationEmail(config.NotificationEmail);
        if (string.IsNullOrWhiteSpace(recipient) || !IsValidEmail(recipient)) return;
        var organizationId = await db.Organizations.AsNoTracking().OrderBy(item => item.CreatedAt)
            .Select(item => (Guid?)item.OrganizationId).FirstOrDefaultAsync(cancellationToken);
        if (organizationId is null) return;
        try
        {
            await emailSender.SendAsync(organizationId.Value, recipient, subject, body, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Betriebliche Benachrichtigung konnte nicht versendet werden.");
        }
    }

    /// <summary>Ermittelt die in appsettings konfigurierte Benachrichtigungsadresse.</summary>
    private static string? ResolveNotificationEmail(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Prüft eine E-Mail-Adresse für betriebliche Benachrichtigungen.</summary>
    private static bool IsValidEmail(string value) =>
        value.Length <= 320 && MailAddress.TryCreate(value, out var address) &&
        string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Liest den freien Speicher eines Zielpfads und liefert bei Fehler keinen Wert.</summary>
    private long? TryGetFreeSpace(string path)
    {
        try { return fileSystem.GetAvailableFreeSpace(path); }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Schreibt einen betrieblichen Änderungsnachweis in den angegebenen DbContext.</summary>
    private static void AddOperationAudit(
        WeVereinDbContext context, string action, string entityType, Guid entityId, string actor,
        string databaseReference, string summary)
    {
        context.OperationAuditEntries.Add(new OperationAuditEntry
        {
            OperationAuditEntryId = Guid.NewGuid(),
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Actor = NormalizeActor(actor),
            DatabaseReference = databaseReference,
            OccurredAt = DateTimeOffset.UtcNow,
            Summary = Truncate(summary, 1000)
        });
    }

    /// <summary>Normalisiert die in appsettings konfigurierte Datenbankreferenz.</summary>
    private static string NormalizeDatabaseReference(string? value)
    {
        var reference = value?.Trim();
        return string.IsNullOrWhiteSpace(reference) ? "default" : reference.Length <= 100 ? reference : reference[..100];
    }

    /// <summary>Erzeugt die Antwort eines Sicherungslaufs.</summary>
    private static BackupRunResponse ToRunResponse(BackupRun run) =>
        new(run.BackupRunId, run.DatabaseReference, run.StartedAt, run.CompletedAt, run.Status,
            run.StorageReference, run.Checksum, run.SizeBytes, run.RetainUntil, run.FailureReason,
            run.FreeSpaceBytes, run.LowDiskSpaceWarning);

    /// <summary>Bereinigt einen Dateinamenbestandteil der Datenbankreferenz.</summary>
    private static string SanitizeFileName(string value) =>
        string.Concat(value.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_'));

    /// <summary>Kürzt eine Meldung auf die zulässige Feldlänge.</summary>
    private static string Truncate(string? value, int length)
    {
        var text = value?.Trim() ?? "";
        return text.Length <= length ? text : text[..length];
    }

    /// <summary>Normalisiert den auslösenden Akteur einer Betriebsaktion.</summary>
    private static string NormalizeActor(string? value)
    {
        var actor = value?.Trim();
        return string.IsNullOrWhiteSpace(actor) ? "Betriebsverantwortung" : actor.Length <= 200 ? actor : actor[..200];
    }

    /// <summary>Formatiert eine Byteanzahl für betriebliche Benachrichtigungen.</summary>
    private static string FormatBytes(long value) =>
        value.ToString("N0", CultureInfo.GetCultureInfo("de-DE")) + " Bytes";

    /// <summary>Löscht eine temporäre Datei ohne Fehler weiterzureichen.</summary>
    private static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Verarbeitet regelmäßig fällige Sicherungsläufe aus appsettings.</summary>
public sealed class BackupBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<BackupSettings> settings,
    ILogger<BackupBackgroundService> logger) : BackgroundService
{
    /// <summary>Prüft in konfigurierbarem Takt die appsettings-Sicherungseinstellungen.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = Math.Clamp(settings.Value.WorkerIntervalSeconds, 5, 86400);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var backups = scope.ServiceProvider.GetRequiredService<IBackupService>();
                await backups.ProcessScheduledAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Planmäßige Datensicherung fehlgeschlagen.");
            }
            try { await timer.WaitForNextTickAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
