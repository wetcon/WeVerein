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
using Microsoft.AspNetCore.DataProtection;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using WeVerein.Api.Contracts;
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
        var controller = new HealthController(db)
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

    /// <summary>Prüft, dass Produktions-Cookies im HTTP-Zugriff ohne Secure-Flag und im HTTPS-Zugriff mit Secure-Flag gesetzt werden.</summary>
    [Fact]
    public async Task ProductionCookiesFollowRequestScheme()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"weverein-cookies-{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new ProductionCookieApplication(databasePath);
            var login = new LoginRequest("admin@example.invalid", "ExamplePassword123!", false);
            using var httpClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("http://localhost"), HandleCookies = false
            });
            using var httpResponse = await httpClient.PostAsJsonAsync("/api/auth/login", login);
            Assert.True(httpResponse.IsSuccessStatusCode, await httpResponse.Content.ReadAsStringAsync());
            var httpCookie = Assert.Single(httpResponse.Headers.GetValues("Set-Cookie"),
                value => value.StartsWith("DeinVerein.Auth=", StringComparison.Ordinal));
            Assert.DoesNotContain("; secure", httpCookie, StringComparison.OrdinalIgnoreCase);

            using var httpsClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"), HandleCookies = false
            });
            using var httpsResponse = await httpsClient.PostAsJsonAsync("/api/auth/login", login);
            Assert.True(httpsResponse.IsSuccessStatusCode, await httpsResponse.Content.ReadAsStringAsync());
            var httpsCookie = Assert.Single(httpsResponse.Headers.GetValues("Set-Cookie"),
                value => value.StartsWith("DeinVerein.Auth=", StringComparison.Ordinal));
            Assert.Contains("; secure", httpsCookie, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var file = databasePath + suffix;
                if (File.Exists(file)) File.Delete(file);
            }
        }
    }

    /// <summary>Prüft, dass die öffentlichen Health-Antworten im Produktionsmodus kein Umgebungsfeld ausgeben.</summary>
    [Fact]
    public async Task HealthResponsesOmitEnvironment()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"weverein-health-{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new ProductionCookieApplication(databasePath);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
            foreach (var path in new[] { "/api/health", "/api/health/ready" })
            {
                using var response = await client.GetAsync(path);
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Assert.False(document.RootElement.TryGetProperty("environment", out _), path);
                Assert.True(document.RootElement.TryGetProperty("version", out _), path);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var file = databasePath + suffix;
                if (File.Exists(file)) File.Delete(file);
            }
        }
    }

    /// <summary>Prüft, dass die Einladungsannahme nach Ausschöpfung der Ratenbegrenzung `AdminLogin` je IP mit 429 antwortet.</summary>
    [Fact]
    public async Task InvitationAcceptanceIsRateLimited()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"weverein-invitation-rate-{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new ProductionCookieApplication(databasePath);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
            var request = new AdministratorInvitationAcceptanceRequest { Token = "ungueltig", Password = "ExamplePassword123!" };
            for (var attempt = 1; attempt <= 20; attempt++)
            {
                using var response = await client.PostAsJsonAsync("/api/administrators/invitations/accept", request);
                Assert.NotEqual(StatusCodes.Status429TooManyRequests, (int)response.StatusCode);
            }
            using var limited = await client.PostAsJsonAsync("/api/administrators/invitations/accept", request);
            Assert.Equal(StatusCodes.Status429TooManyRequests, (int)limited.StatusCode);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var file = databasePath + suffix;
                if (File.Exists(file)) File.Delete(file);
            }
        }
    }

    /// <summary>Lädt eine externe Bereitstellungskonfiguration und lehnt fehlende oder relative Pfade ab.</summary>
    [Fact]
    public void ExternalDeploymentConfigurationIsLoadedAndValidated()
    {
        var path = Path.Combine(Path.GetTempPath(), $"weverein-config-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{\"Backup\":{\"TargetPath\":\"C:\\\\Sicherungen\"},\"Deployment\":{\"RedirectHttpToHttps\":true}}");
        try
        {
            var manager = new Microsoft.Extensions.Configuration.ConfigurationManager();
            manager.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Deployment:ConfigFile"] = path,
                ["Backup:TargetPath"] = "alter Wert"
            });
            DeploymentConfigurationLoader.LoadExternalConfiguration(manager, manager);
            Assert.Equal("C:\\Sicherungen", manager["Backup:TargetPath"]);
            Assert.Equal("True", manager["Deployment:RedirectHttpToHttps"]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }

        var relative = new Microsoft.Extensions.Configuration.ConfigurationManager();
        relative.AddInMemoryCollection(new Dictionary<string, string?> { ["Deployment:ConfigFile"] = "config\\weverein.json" });
        Assert.Contains("absoluter Pfad", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationLoader.LoadExternalConfiguration(relative, relative)).Message);

        var missing = new Microsoft.Extensions.Configuration.ConfigurationManager();
        missing.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Deployment:ConfigFile"] = Path.Combine(Path.GetTempPath(), $"weverein-fehlt-{Guid.NewGuid():N}.json")
        });
        Assert.Contains("nicht gefunden", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationLoader.LoadExternalConfiguration(missing, missing)).Message);
    }

    /// <summary>Lädt ein Zertifikat über den Windows-Zertifikatsspeicher und lehnt unbekannte Fingerabdrücke ab.</summary>
    [Fact]
    public void CertificateStoreValidationLoadsThumbprintAndRejectsUnknownCertificate()
    {
        var environment = new TestEnvironment();
        var unknown = Configuration(new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:Https:Url"] = "https://localhost:5443",
            ["Deployment:TlsCertificate:Thumbprint"] = "0000000000000000000000000000000000000000",
            ["Deployment:TlsCertificate:Store"] = "My",
            ["Deployment:TlsCertificate:Location"] = "CurrentUser"
        });
        Assert.Contains("konnte nicht geladen werden", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateNetwork(unknown, environment)).Message);

        if (!OperatingSystem.IsWindows()) return;
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=weverein-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(2));
        using var persisted = X509CertificateLoader.LoadPkcs12(
            created.Export(X509ContentType.Pfx), null,
            X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.Exportable);
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        store.Add(persisted);
        try
        {
            var stored = Configuration(new Dictionary<string, string?>
            {
                ["Kestrel:Endpoints:Https:Url"] = "https://localhost:5443",
                ["Deployment:TlsCertificate:Thumbprint"] = persisted.Thumbprint,
                ["Deployment:TlsCertificate:Store"] = "My",
                ["Deployment:TlsCertificate:Location"] = "CurrentUser"
            });
            var loaded = DeploymentConfigurationValidator.ValidateNetwork(stored, environment);
            Assert.NotNull(loaded);
            Assert.True(loaded!.HasPrivateKey);
        }
        finally
        {
            store.Remove(persisted);
        }
    }

    /// <summary>Prüft Schlüsselpfad, Weiterleitung, Upload-Limit und Request-Größenberechnung.</summary>
    [Fact]
    public void DeploymentSettingsValidatePathsRedirectAndUploadLimit()
    {
        var valid = Configuration(new Dictionary<string, string?>
        {
            ["Deployment:DataProtectionKeysPath"] = Path.GetFullPath(Path.GetTempPath()),
            ["Deployment:RedirectHttpToHttps"] = "true",
            ["FileStorage:MaxFileSizeBytes"] = (25L * 1024 * 1024).ToString()
        });
        DeploymentConfigurationValidator.ValidateDeploymentSettings(valid);
        Assert.Equal(35L * 1024 * 1024, DeploymentConfigurationValidator.ComputeMaxRequestBodySize(25L * 1024 * 1024));
        Assert.Equal(105L * 1024 * 1024, DeploymentConfigurationValidator.ComputeMaxRequestBodySize(100L * 1024 * 1024));

        var relativeKeys = Configuration(new Dictionary<string, string?> { ["Deployment:DataProtectionKeysPath"] = "keys" });
        Assert.Contains("Deployment:DataProtectionKeysPath", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateDeploymentSettings(relativeKeys)).Message);

        var invalidRedirect = Configuration(new Dictionary<string, string?> { ["Deployment:RedirectHttpToHttps"] = "vielleicht" });
        Assert.Contains("Deployment:RedirectHttpToHttps", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateDeploymentSettings(invalidRedirect)).Message);

        var invalidUpload = Configuration(new Dictionary<string, string?> { ["FileStorage:MaxFileSizeBytes"] = "0" });
        Assert.Contains("FileStorage:MaxFileSizeBytes", Assert.Throws<InvalidOperationException>(() =>
            DeploymentConfigurationValidator.ValidateDeploymentSettings(invalidUpload)).Message);
    }

    /// <summary>Speichert Data-Protection-Schlüssel im konfigurierten Ordner und entschlüsselt Daten über einen neuen Provider.</summary>
    [Fact]
    public async Task DataProtectionKeysPersistInConfiguredDirectory()
    {
        var keyDirectory = Path.Combine(Path.GetTempPath(), $"weverein-keys-{Guid.NewGuid():N}");
        try
        {
            var configuration = Configuration(new Dictionary<string, string?>
            {
                ["Deployment:DataProtectionKeysPath"] = keyDirectory
            });
            var firstServices = new ServiceCollection();
            DeploymentServices.ConfigureDataProtection(firstServices, configuration);
            await using var firstProvider = firstServices.BuildServiceProvider();
            var firstProtector = firstProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Test");
            var protectedValue = firstProtector.Protect("geheim");
            Assert.NotEmpty(Directory.GetFiles(keyDirectory, "*.xml"));

            var secondServices = new ServiceCollection();
            DeploymentServices.ConfigureDataProtection(secondServices, configuration);
            await using var secondProvider = secondServices.BuildServiceProvider();
            var secondProtector = secondProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Test");
            Assert.Equal("geheim", secondProtector.Unprotect(protectedValue));
        }
        finally
        {
            if (Directory.Exists(keyDirectory)) Directory.Delete(keyDirectory, recursive: true);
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

    /// <summary>Startet die Anwendung im Produktionsmodus mit einer frischen Datenbank und Bootstrap-Administratorkonto.</summary>
    private sealed class ProductionCookieApplication(string databasePath) : WebApplicationFactory<Program>
    {
        /// <summary>Konfiguriert Produktionsumgebung, Migrationen und Bootstrap-Werte für den Cookie-Test.</summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            var connectionString = $"Data Source={databasePath};Mode=ReadWriteCreate;Foreign Keys=True";
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Database"] = connectionString,
                    ["Database:ApplyMigrationsOnStartup"] = "true",
                    ["Bootstrap:OrganizationName"] = "Testverein",
                    ["Bootstrap:AdministratorEmail"] = "admin@example.invalid",
                    ["Bootstrap:AdministratorPassword"] = "ExamplePassword123!"
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<WeVereinDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<WeVereinDbContext>>();
                services.AddDbContext<WeVereinDbContext>(options => options.UseSqlite(connectionString));
            });
        }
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
