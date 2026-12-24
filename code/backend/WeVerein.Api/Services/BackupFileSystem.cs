using System.Globalization;

namespace WeVerein.Api.Services;

/// <summary>Kapselt Dateisystem- und Datenträgerprüfungen für die lokale Datensicherung.</summary>
public interface IBackupFileSystem
{
    /// <summary>Prüft, ob das Verzeichnis existiert.</summary>
    bool DirectoryExists(string path);

    /// <summary>Prüft, ob im Verzeichnis eine Datei angelegt und gelöscht werden kann.</summary>
    bool IsDirectoryWritable(string path);

    /// <summary>Liefert eine plattformbezogene Kennung des Datenträgers für einen Pfad.</summary>
    string GetVolumeIdentifier(string path);

    /// <summary>Liefert den aktuell verfügbaren freien Speicher des Datenträgers für einen Pfad.</summary>
    long GetAvailableFreeSpace(string path);
}

/// <summary>Prüft lokale Verzeichnisse, Schreibrechte, Datenträger und freien Speicher.</summary>
public sealed class BackupFileSystem : IBackupFileSystem
{
    /// <summary>Prüft die Existenz eines Verzeichnisses.</summary>
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <summary>Legt eine kurzlebige Testdatei an, um Schreibrechte zu prüfen.</summary>
    public bool IsDirectoryWritable(string path)
    {
        var probe = Path.Combine(path, $".weverein-write-test-{Guid.NewGuid():N}");
        try
        {
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                stream.WriteByte(0);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { /* Aufräumen ist best effort. */ }
            return false;
        }
    }

    /// <summary>Ermittelt den übergeordneten Datenträger beziehungsweise Einhängepunkt eines Pfads.</summary>
    public string GetVolumeIdentifier(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows())
        {
            return (Path.GetPathRoot(fullPath) ?? fullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .ToUpperInvariant();
        }

        var mountPoint = FindUnixMountPoint(fullPath);
        if (mountPoint is not null) return mountPoint;
        return Path.GetPathRoot(fullPath) ?? "/";
    }

    /// <summary>Liefert den freien Speicher des zum Pfad gehörenden Datenträgers.</summary>
    public long GetAvailableFreeSpace(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var volume = GetVolumeIdentifier(fullPath);
        try
        {
            if (OperatingSystem.IsWindows())
                return new DriveInfo(Path.GetPathRoot(fullPath) ?? volume).AvailableFreeSpace;
            var drive = FindDriveInfo(fullPath, volume);
            if (drive is not null) return drive.AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // Rückfall auf den Wurzelpfad unten.
        }
        return new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(fullPath) ?? "C:\\" : "/").AvailableFreeSpace;
    }

    /// <summary>Liest den längsten passenden Einhängepunkt aus der Linux-Mountliste.</summary>
    private static string? FindUnixMountPoint(string fullPath)
    {
        const string mountInfo = "/proc/self/mountinfo";
        if (!File.Exists(mountInfo)) return null;
        try
        {
            string? best = null;
            foreach (var line in File.ReadLines(mountInfo))
            {
                var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length < 5) continue;
                var mountPoint = UnescapeMountField(fields[4]);
                var prefix = mountPoint.EndsWith('/') ? mountPoint : mountPoint + "/";
                if (!string.Equals(fullPath, mountPoint, StringComparison.Ordinal) &&
                    !fullPath.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                if (best is null || mountPoint.Length > best.Length) best = mountPoint;
            }
            return best;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Findet das zur Einhänge- oder Laufwerkskennung passende DriveInfo-Objekt.</summary>
    private static DriveInfo? FindDriveInfo(string fullPath, string volume)
    {
        DriveInfo? best = null;
        foreach (var drive in DriveInfo.GetDrives())
        {
            var root = drive.RootDirectory.FullName;
            var prefix = root.EndsWith('/') ? root : root + "/";
            if (!string.Equals(fullPath, root, StringComparison.Ordinal) &&
                !fullPath.StartsWith(prefix, StringComparison.Ordinal) &&
                !string.Equals(root.TrimEnd('/'), volume.TrimEnd('/'), StringComparison.Ordinal))
                continue;
            if (best is null || root.Length > best.RootDirectory.FullName.Length) best = drive;
        }
        return best;
    }

    /// <summary>Löst die von mountinfo verwendeten Oktal-Escapes in Pfaden auf.</summary>
    private static string UnescapeMountField(string value)
    {
        if (!value.Contains('\\')) return value;
        var result = new System.Text.StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\' && index + 3 < value.Length &&
                int.TryParse(value.AsSpan(index + 1, 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
            {
                result.Append((char)code);
                index += 3;
            }
            else
            {
                result.Append(value[index]);
            }
        }
        return result.ToString();
    }
}
