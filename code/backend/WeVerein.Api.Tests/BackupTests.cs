using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft lokale Datensicherung, appsettings-Konfiguration und Fehlermeldungen.</summary>
public sealed class BackupTests
{
    /// <summary>Prüft die Bindung der Sicherungseinstellungen aus dem appsettings-Abschnitt Backup.</summary>
    [Fact]
    public void BackupSettingsBindFromAppSettingsConfiguration()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Backup:Enabled"] = "true",
            ["Backup:DatabaseReference"] = "verein",
            ["Backup:TargetPath"] = "C:\\Sicherungen",
            ["Backup:Schedule"] = "90",
            ["Backup:RetentionPeriod"] = "14",
            ["Backup:FreeSpaceWarningBytes"] = "2048",
            ["Backup:NotificationEmail"] = "betrieb@example.invalid",
            ["Backup:WorkerIntervalSeconds"] = "120"
        }).Build();

        var bound = configuration.GetSection("Backup").Get<BackupSettings>();

        Assert.NotNull(bound);
        Assert.True(bound!.Enabled);
        Assert.Equal("verein", bound.DatabaseReference);
        Assert.Equal("C:\\Sicherungen", bound.TargetPath);
        Assert.Equal(90, bound.Schedule);
        Assert.Equal(14, bound.RetentionPeriod);
        Assert.Equal(2048, bound.FreeSpaceWarningBytes);
        Assert.Equal("betrieb@example.invalid", bound.NotificationEmail);
        Assert.Equal(120, bound.WorkerIntervalSeconds);
    }

    /// <summary>Prüft, dass ungültige appsettings-Pfade als fehlgeschlagene Läufe gemeldet werden.</summary>
    [Fact]
    public async Task ConfiguredTargetPathIsValidatedOnBackupRun()
    {
        await using var environment = await BackupTestEnvironment.CreateAsync();
        environment.Settings.TargetPath = Path.Combine(environment.RootDirectory, "fehlt");
        var missing = await environment.Service.RunBackupAsync(CancellationToken.None);
        Assert.Equal("Failed", missing!.Status);
        Assert.Contains("existiert nicht", missing.FailureReason);

        environment.Settings.TargetPath = environment.BackupDirectory;
        environment.FileSystem.WritableOverride = false;
        var unwritable = await environment.Service.RunBackupAsync(CancellationToken.None);
        Assert.Equal("Failed", unwritable!.Status);
        Assert.Contains("nicht beschreibbar", unwritable.FailureReason);
        environment.FileSystem.WritableOverride = null;

        var sameDiskDirectory = Path.Combine(environment.DatabaseDirectory, "backup");
        Directory.CreateDirectory(sameDiskDirectory);
        environment.Settings.TargetPath = sameDiskDirectory;
        environment.FileSystem.VolumeResolver = _ => "same-volume";
        var sameDisk = await environment.Service.RunBackupAsync(CancellationToken.None);
        Assert.Equal("Succeeded", sameDisk!.Status);
        Assert.True(File.Exists(sameDisk.StorageReference));
        Assert.Equal(3, (await environment.Service.ListRunsAsync(CancellationToken.None)).Count);
        Assert.Equal(2, environment.EmailSender.Messages.Count(message =>
            message.Recipient == "betrieb@example.invalid" && message.Subject.Contains("Sicherung fehlgeschlagen")));
    }

    /// <summary>Prüft, dass ein Sicherungsartefakt außerhalb der Anwendung wiederhergestellt und geöffnet werden kann.</summary>
    [Fact]
    public async Task BackupArtifactCanBeRestoredOutsideApplication()
    {
        await using var environment = await BackupTestEnvironment.CreateAsync();
        var run = await environment.Service.RunBackupAsync(CancellationToken.None);
        Assert.NotNull(run);
        Assert.Equal("Succeeded", run!.Status);
        using (var stream = File.OpenRead(run.StorageReference!))
            Assert.Equal(run.Checksum, Convert.ToHexString(SHA256.HashData(stream)));
        var restorePath = Path.Combine(environment.BackupDirectory, "wiederhergestellt.db");
        ExtractDatabase(run.StorageReference!, Path.GetFileName(environment.DatabasePath), restorePath);
        await using var connection = new SqliteConnection($"Data Source={restorePath};Mode=ReadWriteCreate");
        await connection.OpenAsync();
        await using var integrity = connection.CreateCommand();
        integrity.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", Convert.ToString(await integrity.ExecuteScalarAsync()));
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Organizations";
        Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync()));
    }

    /// <summary>Prüft, dass das Archiv die Dateiablage in ihrer Ordnerstruktur enthält und ein fehlender Inhalt den Lauf ohne Artefakt verwirft.</summary>
    [Fact]
    public async Task BackupArchiveContainsStoredFilesAndRejectsMissingOnes()
    {
        await using var environment = await BackupTestEnvironment.CreateAsync();
        var key = Guid.NewGuid().ToString("N");
        var content = "Vereinsdatei"u8.ToArray();
        await environment.Contents.WriteAsync(key, new MemoryStream(content), 1024, CancellationToken.None);
        environment.Db.FileEntries.Add(new FileEntry
        {
            FileEntryId = Guid.NewGuid(), OrganizationId = environment.Db.Organizations.Single().OrganizationId,
            Name = "satzung.pdf", StorageKey = key, MimeType = "application/pdf", SizeBytes = content.Length,
            ContentSha256 = Convert.ToHexStringLower(SHA256.HashData(content)), UploadedBy = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow, ModifiedAt = DateTimeOffset.UtcNow
        });
        await environment.Db.SaveChangesAsync();
        environment.Settings.DatabaseReference = "andere-referenz";

        var unrelatedSnapshot = Path.Combine(environment.BackupDirectory, "anderer-lauf.db.tmp");
        File.WriteAllText(unrelatedSnapshot + "-wal", "fremd");
        File.WriteAllText(unrelatedSnapshot + "-shm", "fremd");
        var snapshots = new List<string>();
        var contents = new InterceptingContentStore(environment.Contents, () =>
        {
            var snapshot = Assert.Single(Directory.GetFiles(environment.BackupDirectory, "weverein-*.db.tmp"));
            snapshots.Add(snapshot);
            File.WriteAllText(snapshot + "-wal", "temporär");
            File.WriteAllText(snapshot + "-shm", "temporär");
        });
        var service = new BackupService(environment.Db, Options.Create(environment.Settings), environment.FileSystem,
            contents, environment.EmailSender, NullLogger<BackupService>.Instance);

        var run = await service.RunBackupAsync(CancellationToken.None);
        Assert.Equal("Succeeded", run!.Status);
        using (var archive = ZipFile.OpenRead(run.StorageReference!))
        {
            Assert.NotNull(archive.GetEntry(Path.GetFileName(environment.DatabasePath)));
            Assert.NotNull(archive.GetEntry("test.db"));
            Assert.Null(archive.GetEntry("datenbank.db"));
            var entry = archive.GetEntry($"Dateiablage/{key[..2]}/{key}");
            Assert.NotNull(entry);
            using var reader = new StreamReader(entry!.Open());
            Assert.Equal("Vereinsdatei", await reader.ReadToEndAsync());
        }

        File.Delete(environment.Contents.PathFor(key));
        var failed = await service.RunBackupAsync(CancellationToken.None);
        Assert.Equal("Failed", failed!.Status);
        Assert.Contains("fehlt in der Dateiablage", failed.FailureReason);
        Assert.Null(failed.StorageReference);
        contents.Cancel = true;
        await Assert.ThrowsAsync<OperationCanceledException>(() => service.RunBackupAsync(CancellationToken.None));
        Assert.Equal(3, snapshots.Count);
        foreach (var snapshot in snapshots)
        {
            Assert.False(File.Exists(snapshot));
            Assert.False(File.Exists(snapshot + "-wal"));
            Assert.False(File.Exists(snapshot + "-shm"));
        }
        Assert.True(File.Exists(unrelatedSnapshot + "-wal"));
        Assert.True(File.Exists(unrelatedSnapshot + "-shm"));
    }

    /// <summary>Prüft deaktivierte Einstellungen und planmäßige Sicherung aus appsettings.</summary>
    [Fact]
    public async Task DisabledSettingsDoNotRunAndScheduledRunCreatesBackup()
    {
        await using var environment = await BackupTestEnvironment.CreateAsync();
        environment.Settings.Enabled = false;
        await environment.Service.ProcessScheduledAsync(CancellationToken.None);
        Assert.Empty(await environment.Service.ListRunsAsync(CancellationToken.None));

        environment.Settings.Enabled = true;
        await environment.Service.ProcessScheduledAsync(CancellationToken.None);
        var run = Assert.Single(await environment.Service.ListRunsAsync(CancellationToken.None));
        Assert.Equal("Succeeded", run.Status);
        Assert.Equal("test", run.DatabaseReference);
        Assert.True(File.Exists(run.StorageReference));
    }

    /// <summary>Prüft Artefakt, Prüfsumme, Freiraumwarnung, fehlgeschlagenen Lauf und E-Mail-Meldungen.</summary>
    [Fact]
    public async Task BackupRunCreatesArtifactReportsLowSpaceAndFailure()
    {
        await using var environment = await BackupTestEnvironment.CreateAsync();
        var first = await environment.Service.RunBackupAsync(CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal("Succeeded", first!.Status);
        Assert.NotNull(first.CompletedAt);
        Assert.NotNull(first.Checksum);
        Assert.NotNull(first.SizeBytes);
        Assert.True(File.Exists(first.StorageReference));
        Assert.Equal(first.CompletedAt!.Value.AddDays(30), first.RetainUntil);
        using (var stream = File.OpenRead(first.StorageReference!))
            Assert.Equal(first.Checksum, Convert.ToHexString(SHA256.HashData(stream)));
        var extracted = Path.Combine(environment.BackupDirectory, "pruefung.db");
        ExtractDatabase(first.StorageReference!, Path.GetFileName(environment.DatabasePath), extracted);
        await using (var connection = new SqliteConnection($"Data Source={extracted};Mode=ReadOnly"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM Organizations";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync()));
        }
        Assert.Empty(environment.EmailSender.Messages);

        environment.FileSystem.AvailableFreeSpace = 50;
        var warning = await environment.Service.RunBackupAsync(CancellationToken.None);
        Assert.Equal("Succeeded", warning!.Status);
        Assert.True(warning.LowDiskSpaceWarning);
        Assert.Equal(50, warning.FreeSpaceBytes);
        Assert.Contains(environment.EmailSender.Messages, message => message.Subject.Contains("Wenig freier Speicher"));

        environment.FileSystem.DirectoryExistsOverride = false;
        var failed = await environment.Service.RunBackupAsync(CancellationToken.None);
        Assert.Equal("Failed", failed!.Status);
        Assert.Contains("existiert nicht", failed.FailureReason);
        Assert.Null(failed.StorageReference);
        Assert.Contains(environment.EmailSender.Messages, message =>
            message.Recipient == "betrieb@example.invalid" && message.Subject.Contains("Sicherung fehlgeschlagen"));
        Assert.Contains(await environment.Db.OperationAuditEntries.AsNoTracking().ToListAsync(),
            entry => entry.Action == "BackupStarted");
        Assert.Contains(await environment.Db.OperationAuditEntries.AsNoTracking().ToListAsync(),
            entry => entry.Action == "BackupFailed");
    }

    /// <summary>Entpackt den Datenbankeintrag eines Sicherungsarchivs in eine eigene Datei.</summary>
    private static void ExtractDatabase(string archivePath, string databaseFileName, string destinationPath)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        archive.GetEntry(databaseFileName)!.ExtractToFile(destinationPath, overwrite: true);
    }

    /// <summary>Erzeugt während des Archivschreibens kontrolliert temporäre Begleitdateien für den Bereinigungstest.</summary>
    private sealed class InterceptingContentStore(IFileContentStore inner, Action onPathFor) : IFileContentStore
    {
        public bool Cancel { get; set; }

        /// <summary>Leitet das Speichern an die eigentliche Dateiablage weiter.</summary>
        public Task<StoredFileContent> WriteAsync(string storageKey, Stream content, long maxBytes, CancellationToken cancellationToken) =>
            inner.WriteAsync(storageKey, content, maxBytes, cancellationToken);

        /// <summary>Öffnet Inhalte über die eigentliche Dateiablage.</summary>
        public Stream OpenContent(string storageKey, string? contentSha256, byte[]? legacyContent) =>
            inner.OpenContent(storageKey, contentSha256, legacyContent);

        /// <summary>Entfernt Inhalte über die eigentliche Dateiablage.</summary>
        public void Delete(string storageKey) => inner.Delete(storageKey);

        /// <summary>Erzeugt Begleitdateien und simuliert optional einen Abbruch während des Laufs.</summary>
        public string PathFor(string storageKey)
        {
            onPathFor();
            if (Cancel) throw new OperationCanceledException();
            return inner.PathFor(storageKey);
        }
    }

    /// <summary>Stellt eine isolierte Datei-Datenbank mit Testdateisystem und E-Mail-Aufzeichnung bereit.</summary>
    private sealed class BackupTestEnvironment : IAsyncDisposable
    {
        public string RootDirectory { get; private init; } = "";
        public string DatabaseDirectory { get; private init; } = "";
        public string BackupDirectory { get; private init; } = "";
        public string DatabasePath { get; private init; } = "";
        public required WeVereinDbContext Db { get; init; }
        public required BackupSettings Settings { get; init; }
        public required FakeBackupFileSystem FileSystem { get; init; }
        public required FileContentStore Contents { get; init; }
        public required RecordingEmailSender EmailSender { get; init; }
        public required BackupService Service { get; init; }

        /// <summary>Legt Datenbank, Verzeichnisse und den zu testenden Dienst an.</summary>
        public static async Task<BackupTestEnvironment> CreateAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "weverein-backup-tests", Guid.NewGuid().ToString("N"));
            var databaseDirectory = Path.Combine(root, "data");
            var backupDirectory = Path.Combine(root, "backup");
            Directory.CreateDirectory(databaseDirectory);
            Directory.CreateDirectory(backupDirectory);
            var databasePath = Path.Combine(databaseDirectory, "test.db");
            var options = new DbContextOptionsBuilder<WeVereinDbContext>()
                .UseSqlite($"Data Source={databasePath};Foreign Keys=True").Options;
            var db = new WeVereinDbContext(options);
            await db.Database.MigrateAsync();
            db.Organizations.Add(new Organization
            {
                OrganizationId = Guid.NewGuid(), Name = "Testverein", CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
            var fileSystem = new FakeBackupFileSystem(databaseDirectory);
            var contents = new FileContentStore(Path.Combine(root, "dateiablage"));
            var emailSender = new RecordingEmailSender();
            var settings = new BackupSettings
            {
                Enabled = true,
                DatabaseReference = "test",
                TargetPath = backupDirectory,
                Schedule = 60,
                RetentionPeriod = 30,
                FreeSpaceWarningBytes = 100,
                NotificationEmail = "betrieb@example.invalid",
                WorkerIntervalSeconds = 60
            };
            return new BackupTestEnvironment
            {
                RootDirectory = root,
                DatabaseDirectory = databaseDirectory,
                BackupDirectory = backupDirectory,
                DatabasePath = databasePath,
                Db = db,
                Settings = settings,
                FileSystem = fileSystem,
                Contents = contents,
                EmailSender = emailSender,
                Service = new BackupService(db, Options.Create(settings), fileSystem, contents, emailSender,
                    NullLogger<BackupService>.Instance)
            };
        }

        /// <summary>Räumt Datenbank, Sicherungen und temporäre Verzeichnisse auf.</summary>
        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(RootDirectory)) Directory.Delete(RootDirectory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Simuliert Datenträger, Schreibrechte und freien Speicher für die Sicherungstests.</summary>
    private sealed class FakeBackupFileSystem(string databaseDirectory) : IBackupFileSystem
    {
        private readonly BackupFileSystem inner = new();
        private readonly string databaseDirectory = Path.GetFullPath(databaseDirectory);
        public long AvailableFreeSpace { get; set; } = 10L * 1024 * 1024 * 1024;
        public bool? WritableOverride { get; set; }
        public bool? DirectoryExistsOverride { get; set; }
        public Func<string, string>? VolumeResolver { get; set; }

        /// <summary>Prüft die Verzeichnisexistenz mit optionaler Überschreibung.</summary>
        public bool DirectoryExists(string path) => DirectoryExistsOverride ?? inner.DirectoryExists(path);

        /// <summary>Prüft Schreibrecht mit optionaler Überschreibung.</summary>
        public bool IsDirectoryWritable(string path) => WritableOverride ?? inner.IsDirectoryWritable(path);

        /// <summary>Liefert eine simulierte Datenträgerkennung.</summary>
        public string GetVolumeIdentifier(string path)
        {
            if (VolumeResolver is not null) return VolumeResolver(path);
            var fullPath = Path.GetFullPath(path);
            return fullPath.StartsWith(databaseDirectory, StringComparison.OrdinalIgnoreCase) ? "database-volume" : "backup-volume";
        }

        /// <summary>Liefert den simulierten freien Speicher.</summary>
        public long GetAvailableFreeSpace(string path) => AvailableFreeSpace;
    }

    /// <summary>Erfasst betriebliche Benachrichtigungsmails ohne SMTP-Zugriff.</summary>
    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<(Guid OrganizationId, string Recipient, string Subject, string Body)> Messages { get; } = [];

        /// <summary>Speichert Empfänger, Betreff und Text einer Benachrichtigung.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken)
        {
            Messages.Add((organizationId, recipientEmail, subject, body));
            return Task.CompletedTask;
        }
    }
}
