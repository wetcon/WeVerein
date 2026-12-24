using WeVerein.Api.Security;
using Microsoft.Data.Sqlite;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die Begrenzung des UI-Test-Resets auf die isolierte SQLite-Datei.</summary>
public sealed class UiTestDatabaseGuardTests
{
    /// <summary>Lehnt andere Dateien, In-Memory-Datenbanken und das automatische Anlegen ab.</summary>
    [Fact]
    public void AllowsOnlyDedicatedExistingDatabase()
    {
        Assert.False(UiTestDatabaseGuard.IsAllowed(null));
        Assert.False(UiTestDatabaseGuard.IsAllowed("invalid"));
        Assert.False(UiTestDatabaseGuard.IsAllowed("Data Source=:memory:;Mode=Memory"));
        Assert.False(UiTestDatabaseGuard.IsAllowed("Data Source=weverein.db;Mode=ReadWrite"));
        var connection = new SqliteConnectionStringBuilder { DataSource = UiTestDatabaseGuard.DatabasePath, Mode = SqliteOpenMode.ReadWrite };
        Assert.True(UiTestDatabaseGuard.IsAllowed(connection.ToString()));
        connection.Mode = SqliteOpenMode.ReadWriteCreate;
        Assert.False(UiTestDatabaseGuard.IsAllowed(connection.ToString()));
    }
}
