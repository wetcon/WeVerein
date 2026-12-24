using System.Data;
using WeVerein.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Security;

/// <summary>Begrenzt den UI-Test-Reset auf eine eigens markierte SQLite-Testdatei.</summary>
public static class UiTestDatabaseGuard
{
    /// <summary>Liefert den fest vorgegebenen Pfad der isolierten Testdatenbank.</summary>
    public static string DatabasePath => Path.Combine(Path.GetTempPath(), "weverein-ui-tests", "weverein-ui-tests.db");

    /// <summary>Erlaubt ausschließlich den fest vorgegebenen absoluten Testpfad ohne Dateierstellung durch SQLite.</summary>
    public static bool IsAllowed(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        try
        {
            var connection = new SqliteConnectionStringBuilder(connectionString);
            return connection.Mode == SqliteOpenMode.ReadWrite &&
                   Path.IsPathFullyQualified(connection.DataSource) &&
                   PathsEqual(connection.DataSource, DatabasePath);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Erstellt eine Markierung ausschließlich in einer neu angelegten Testdatei.</summary>
    public static async Task PrepareAsync(string connectionString, CancellationToken cancellationToken)
    {
        if (!IsAllowed(connectionString) || !HasNoLinks(DatabasePath))
            throw new InvalidOperationException("The UI test database path is not safe.");
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        if (!HasNoLinks(DatabasePath))
            throw new InvalidOperationException("The UI test database path contains a link.");
        if (File.Exists(DatabasePath)) return;

        await using (new FileStream(DatabasePath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE weverein_ui_test_marker (marker TEXT NOT NULL); " +
                              "INSERT INTO weverein_ui_test_marker VALUES ('weverein-ui-tests-only');";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Prüft die aktive Datei und ihre Markierung, bevor Testdaten geändert werden.</summary>
    public static async Task<bool> IsMarkedAsync(WeVereinDbContext dbContext, CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsSqlite() ||
            !IsAllowed(dbContext.Database.GetConnectionString()) ||
            !HasNoLinks(DatabasePath) || !File.Exists(DatabasePath))
            return false;

        var connection = dbContext.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await dbContext.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (!PathsEqual(connection.DataSource, DatabasePath)) return false;
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'weverein_ui_test_marker'";
            if (Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) != 1) return false;
            command.CommandText = "SELECT COUNT(*) FROM weverein_ui_test_marker WHERE marker = 'weverein-ui-tests-only'";
            return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) == 1;
        }
        finally
        {
            if (opened) await dbContext.Database.CloseConnectionAsync();
        }
    }

    /// <summary>Vergleicht absolute Pfade unter Berücksichtigung des Betriebssystems.</summary>
    private static bool PathsEqual(string left, string right) =>
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Lehnt symbolische Links in der Testdatei und ihren übergeordneten Verzeichnissen ab.</summary>
    private static bool HasNoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                return false;
        }
        return true;
    }
}
