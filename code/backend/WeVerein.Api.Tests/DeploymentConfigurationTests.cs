using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Bereitstellungsparameter, Health-Endpunkte, Sicherheitsheader und den Produktions-Erststart.</summary>
public sealed class DeploymentConfigurationTests
{
    /// <summary>Lehnt gleiche HTTP- und HTTPS-Ports sowie fehlende Zertifikatsangaben ab.</summary>
    [Fact]
    public void NetworkValidationRejectsEqualPortsAndMissingCertificate()
    {
        var environment = new TestEnvironment();
        var equalPorts = Configuration(new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:Http:Url"] = "http://localhost:5253",
            ["Kestrel:Endpoints:Https:Url"] = "https://localhost:5253"
        });
        var equal = Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateNetwork(equalPorts, environment));
        Assert.Contains("verschieden", equal.Message);

        var missingCertificate = Configuration(new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:Https:Url"] = "https://localhost:5443"
        });
        var missing = Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateNetwork(missingCertificate, environment));
        Assert.Contains("Certificate:Path", missing.Message);

        var invalidCertificatePath = Path.Combine(Path.GetTempPath(), $"weverein-cert-{Guid.NewGuid():N}.pfx");
        File.WriteAllText(invalidCertificatePath, "kein Zertifikat");
        try
        {
            var invalid = Configuration(new Dictionary<string, string?>
            {
                ["Kestrel:Endpoints:Https:Url"] = "https://localhost:5443",
                ["Kestrel:Endpoints:Https:Certificate:Path"] = invalidCertificatePath,
                ["Kestrel:Endpoints:Https:Certificate:Password"] = "secret"
            });
            var exception = Assert.Throws<InvalidOperationException>(() =>
                DeploymentConfigurationValidator.ValidateNetwork(invalid, environment));
            Assert.Contains("konnte nicht geladen werden", exception.Message);
            Assert.DoesNotContain("secret", exception.Message);
        }
        finally
        {
            if (File.Exists(invalidCertificatePath)) File.Delete(invalidCertificatePath);
        }

        var httpOnly = Configuration(new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:Http:Url"] = "http://localhost:5253"
        });
        DeploymentConfigurationValidator.ValidateNetwork(httpOnly, environment);
    }

    /// <summary>Benennt ungültige Backup-Schlüssel und akzeptiert gültige Werte.</summary>
    [Fact]
    public void BackupSettingsValidationNamesInvalidKeys()
    {
        var valid = new BackupSettings
        {
            Enabled = true, TargetPath = Path.GetFullPath(Path.GetTempPath()), Schedule = 1440,
            RetentionPeriod = 30, FreeSpaceWarningBytes = 100, WorkerIntervalSeconds = 60,
            NotificationEmail = "betrieb@example.invalid"
        };
        DeploymentConfigurationValidator.ValidateBackupSettings(valid);

        Assert.Contains("Backup:Schedule", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateBackupSettings(new BackupSettings { Schedule = 0, TargetPath = valid.TargetPath })).Message);
        Assert.Contains("Backup:RetentionPeriod", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateBackupSettings(new BackupSettings { TargetPath = valid.TargetPath, RetentionPeriod = 0 })).Message);
        Assert.Contains("Backup:FreeSpaceWarningBytes", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateBackupSettings(new BackupSettings { TargetPath = valid.TargetPath, FreeSpaceWarningBytes = -1 })).Message);
        Assert.Contains("Backup:WorkerIntervalSeconds", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateBackupSettings(new BackupSettings { TargetPath = valid.TargetPath, WorkerIntervalSeconds = 1 })).Message);
        Assert.Contains("Backup:TargetPath", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateBackupSettings(new BackupSettings { TargetPath = "relativ" })).Message);
        Assert.Contains("Backup:NotificationEmail", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateBackupSettings(new BackupSettings
            {
                TargetPath = valid.TargetPath, NotificationEmail = "keine-adresse"
            })).Message);
    }

    /// <summary>Meldet Liveness und Datenbankbereitschaft ohne sensible Details.</summary>
    [Fact]
    public async Task HealthEndpointsReportLivenessAndReadiness()
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new WeVereinDbContext(options);
        var controller = new HealthController(db, new TestEnvironment())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var liveResult = Assert.IsAssignableFrom<ObjectResult>(controller.Liveness().Result);
        var live = Assert.IsType<HealthResponse>(liveResult.Value);
        Assert.Equal("ok", live.Status);
        var readyResult = Assert.IsAssignableFrom<ObjectResult>((await controller.Readiness(CancellationToken.None)).Result);
        var ready = Assert.IsType<HealthResponse>(readyResult.Value);
        Assert.Equal("ready", ready.Status);
        Assert.True(ready.Database);
    }

    /// <summary>Setzt Sicherheitsheader und HSTS außerhalb der Entwicklung bei HTTPS.</summary>
    [Fact]
    public async Task SecurityHeadersAreAddedToResponses()
    {
        var environment = new TestEnvironment { EnvironmentName = "Production" };
        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask, environment);
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        await middleware.InvokeAsync(context);
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"]);
        Assert.Equal("strict-origin-when-cross-origin", context.Response.Headers["Referrer-Policy"]);
        Assert.Equal("camera=(), microphone=(), geolocation=()", context.Response.Headers["Permissions-Policy"]);
        Assert.Contains("max-age=31536000", context.Response.Headers["Strict-Transport-Security"].ToString());
    }

    /// <summary>Verweigert den Produktionsstart mit leerer Datenbank ohne Bootstrap-Zugangsdaten.</summary>
    [Fact]
    public async Task ProductionEmptyDatabaseWithoutBootstrapFails()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"weverein-production-bootstrap-{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new ProductionBootstrapApplication(databasePath);
            var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
            Assert.Contains("Bootstrap:OrganizationName", exception.ToString());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath)) File.Delete(databasePath);
        }
    }

    /// <summary>Erstellt eine Konfiguration aus den angegebenen Schlüssel-Wert-Paaren.</summary>
    private static IConfiguration Configuration(IReadOnlyDictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    /// <summary>Stellt eine einfache Testumgebung mit Inhaltspfad bereit.</summary>
    private sealed class TestEnvironment : IWebHostEnvironment
    {
        /// <summary>Name der Umgebung für Tests.</summary>
        public string EnvironmentName { get; set; } = "Development";
        /// <summary>Anwendungsname der Testumgebung.</summary>
        public string ApplicationName { get; set; } = "WeVerein.Api.Tests";
        /// <summary>Webstammverzeichnis der Testumgebung.</summary>
        public string WebRootPath { get; set; } = Path.GetTempPath();
        /// <summary>Dateianbieter des Webstammverzeichnisses.</summary>
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        /// <summary>Inhaltspfad der Testumgebung.</summary>
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        /// <summary>Dateianbieter des Inhaltspfads.</summary>
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>Startet die Anwendung im Produktionsmodus mit leerer Datenbank ohne Bootstrap-Werte.</summary>
    private sealed class ProductionBootstrapApplication(string databasePath) : WebApplicationFactory<Program>
    {
        /// <summary>Konfiguriert Produktionsumgebung und frische SQLite-Datenbank ohne Bootstrap-Angaben.</summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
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
