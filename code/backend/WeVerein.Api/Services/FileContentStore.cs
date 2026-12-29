using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace WeVerein.Api.Services;

/// <summary>Wird ausgelöst, wenn ein Dateiinhalt die erlaubte Größe überschreitet.</summary>
public sealed class FileContentTooLargeException(long maximumBytes)
    : ArgumentException($"Die Datei überschreitet die maximale Größe von {maximumBytes} Byte.")
{
    /// <summary>Die erlaubte Größe in Bytes, die überschritten wurde.</summary>
    public long MaximumBytes { get; } = maximumBytes;
}

/// <summary>Ergebnis einer gespeicherten Datei mit tatsächlicher Größe und SHA-256-Prüfsumme in Kleinbuchstaben.</summary>
public sealed record StoredFileContent(long SizeBytes, string Sha256);

/// <summary>Speichert Dateiinhalte außerhalb der Datenbank und liefert sie als Stream zurück.</summary>
public interface IFileContentStore
{
    /// <summary>Schreibt den Inhalt unter dem Schlüssel; bei Überschreitung der Grenze bleibt nichts zurück.</summary>
    Task<StoredFileContent> WriteAsync(string storageKey, Stream content, long maxBytes, CancellationToken cancellationToken);

    /// <summary>Liefert den Inhalt einer Datei als Stream: aus der Ablage, wenn eine Prüfsumme vorliegt, sonst aus dem älteren Datenbankinhalt.</summary>
    Stream OpenContent(string storageKey, string? contentSha256, byte[]? legacyContent);

    /// <summary>Entfernt den Inhalt eines Schlüssels; fehlende Dateien sind kein Fehler.</summary>
    void Delete(string storageKey);

    /// <summary>Liefert den Dateipfad eines Schlüssels in der Ablage; ungültige Schlüssel lösen ArgumentException aus.</summary>
    string PathFor(string storageKey);
}

/// <summary>Legt Dateien unter einem Wurzelordner ab, aufgeteilt nach den ersten zwei Zeichen des Schlüssels.</summary>
public sealed partial class FileContentStore(string rootDirectory) : IFileContentStore
{
    private const int BufferSize = 81920;
    private readonly string root = Path.GetFullPath(rootDirectory);

    /// <summary>Ermittelt den Wurzelordner aus `FileStorage:Root` oder neben der SQLite-Datei im Ordner „Dateiablage“.</summary>
    public static string ResolveRoot(IConfiguration configuration, string? databaseConnectionString)
    {
        var configured = configuration["FileStorage:Root"];
        if (!string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(configured.Trim());
        if (!string.IsNullOrWhiteSpace(databaseConnectionString))
        {
            var dataSource = new SqliteConnectionStringBuilder(databaseConnectionString).DataSource;
            if (!string.IsNullOrWhiteSpace(dataSource) && dataSource != ":memory:")
                return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dataSource)) ?? AppContext.BaseDirectory, "Dateiablage");
        }
        return Path.Combine(AppContext.BaseDirectory, "Dateiablage");
    }

    /// <summary>Schreibt den Inhalt zunächst in eine temporäre Datei, berechnet dabei die Prüfsumme und benennt sie erst danach um.</summary>
    public async Task<StoredFileContent> WriteAsync(string storageKey, Stream content, long maxBytes, CancellationToken cancellationToken)
    {
        var path = PathFor(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            long size = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[BufferSize];
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                BufferSize, FileOptions.Asynchronous))
            {
                int read;
                while ((read = await content.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
                {
                    size += read;
                    if (size > maxBytes) throw new FileContentTooLargeException(maxBytes);
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }
            File.Move(temporary, path, overwrite: false);
            return new StoredFileContent(size, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    /// <summary>Liefert den Stream aus der Ablage oder einen Speicherstream des älteren Datenbankinhalts.</summary>
    public Stream OpenContent(string storageKey, string? contentSha256, byte[]? legacyContent) =>
        contentSha256 is null
            ? new MemoryStream(legacyContent ?? [], writable: false)
            : new FileStream(PathFor(storageKey), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <summary>Entfernt die Datei; verwaiste Dateien, die sich nicht löschen lassen, bleiben bis zum Aufräumen bestehen.</summary>
    public void Delete(string storageKey) => TryDelete(PathFor(storageKey));

    /// <summary>Bildet den Dateipfad zu einem Schlüssel und lehnt alles ab, was kein 32-stelliger Hexwert ist.</summary>
    public string PathFor(string storageKey)
    {
        if (!StorageKeyPattern().IsMatch(storageKey)) throw new ArgumentException("Der Speicherschlüssel ist ungültig.");
        return Path.Combine(root, storageKey[..2], storageKey);
    }

    /// <summary>Entfernt eine Datei, ignoriert fehlende Dateien und Sperren des Betriebssystems.</summary>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex StorageKeyPattern();
}
