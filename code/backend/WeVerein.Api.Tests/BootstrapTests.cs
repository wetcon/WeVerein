using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WeVerein.Api.Data;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die Ersteinrichtung bei leerer Datenbank ohne Bootstrap-Angaben.</summary>
public sealed class BootstrapTests
{
    /// <summary>Legt bei leerer Datenbank ohne Bootstrap-Angaben den Standardverein und Standardadministrator an.</summary>
    [Fact]
    public async Task EmptyDatabaseWithoutBootstrapConfigurationUsesDefaults()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"weverein-bootstrap-{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new DefaultBootstrapApplication(databasePath);
            using var client = factory.CreateClient(
                new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            var login = await client.PostAsJsonAsync("/api/auth/login",
                new { email = "admin@meinverein", password = "admin", rememberMe = false });
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

            using var session = await client.GetAsync("/api/auth/session");
            Assert.Equal(HttpStatusCode.OK, session.StatusCode);
            var body = await session.Content.ReadFromJsonAsync<SessionResponse>();
            Assert.Equal("MeinVerein", body!.OrganizationName);
            Assert.Equal("admin@meinverein", body.Email);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath)) File.Delete(databasePath);
        }
    }

    /// <summary>Enthält die für die Prüfung der Standardsitzung benötigten Sitzungsdaten.</summary>
    private sealed record SessionResponse(string Email, string[] Permissions, string OrganizationName);

    /// <summary>Startet die echte Anwendung mit frischer SQLite-Datei und ohne Bootstrap-Konfiguration.</summary>
    private sealed class DefaultBootstrapApplication(string databasePath) : WebApplicationFactory<Program>
    {
        /// <summary>Konfiguriert eine neue SQLite-Datenbank mit Migrationen, aber ohne Bootstrap-Werte.</summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            var connectionString = $"Data Source={databasePath};Mode=ReadWriteCreate;Foreign Keys=True";
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Database"] = connectionString,
                    ["Database:ApplyMigrationsOnStartup"] = "true",
                    ["Bootstrap:OrganizationName"] = "",
                    ["Bootstrap:AdministratorEmail"] = "",
                    ["Bootstrap:AdministratorPassword"] = ""
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<WeVereinDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<WeVereinDbContext>>();
                services.AddDbContext<WeVereinDbContext>(options => options.UseSqlite(connectionString));
            });
        }
    }
}
