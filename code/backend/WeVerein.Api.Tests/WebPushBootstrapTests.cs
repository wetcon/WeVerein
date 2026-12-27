using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WeVerein.Api.Data;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die Erzeugung und verschlüsselte Ablage des VAPID-Schlüsselpaars beim Erststart.</summary>
public sealed class WebPushBootstrapTests
{
    /// <summary>Erzeugt zwei unterschiedliche Schlüsselpaare im gültigen VAPID-Format, die signieren und prüfen können.</summary>
    [Fact]
    public void GeneratedKeyPairUsesVapidFormatAndMatches()
    {
        var first = WebPushKeyPairGenerator.Generate();
        var second = WebPushKeyPairGenerator.Generate();
        Assert.NotEqual(first.PublicKey, second.PublicKey);
        Assert.NotEqual(first.PrivateKey, second.PrivateKey);

        var publicBytes = WebEncoders.Base64UrlDecode(first.PublicKey);
        var privateBytes = WebEncoders.Base64UrlDecode(first.PrivateKey);
        Assert.Equal(65, publicBytes.Length);
        Assert.Equal(4, publicBytes[0]);
        Assert.Equal(32, privateBytes.Length);

        var point = new ECPoint { X = publicBytes[1..33], Y = publicBytes[33..] };
        using var signer = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = privateBytes, Q = point });
        using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = point });
        var sample = new byte[] { 1, 2, 3 };
        Assert.True(verifier.VerifyData(sample, signer.SignData(sample, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256));
    }

    /// <summary>Legt beim Erststart verschlüsselte VAPID-Werte an, die sofort über die API als konfiguriert gelten.</summary>
    [Fact]
    public async Task BootstrapGeneratesEncryptedVapidSettingsAndEndpointReportsConfigured()
    {
        var paths = new TemporaryDatabase();
        try
        {
            await using var factory = new WebPushBootstrapApplication(paths.DatabasePath, paths.KeysPath, "mailto:admin@example.invalid", true);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login",
                new { email = "admin@example.invalid", password = "ExamplePassword123!", rememberMe = false })).StatusCode);

            using var response = await client.GetAsync("/api/organization/web-push-settings");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.True(body.RootElement.GetProperty("isConfigured").GetBoolean());
            Assert.True(body.RootElement.GetProperty("hasPrivateKey").GetBoolean());
            Assert.False(body.RootElement.GetProperty("usesFallback").GetBoolean());
            Assert.Equal("mailto:admin@example.invalid", body.RootElement.GetProperty("subject").GetString());

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var stored = await db.OrganizationWebPushSettings.AsNoTracking().SingleAsync();
            Assert.False(string.IsNullOrWhiteSpace(stored.EncryptedPrivateKey));
            var protector = scope.ServiceProvider.GetRequiredService<IWebPushSettingsProtector>();
            var privateKey = protector.Unprotect(stored.EncryptedPrivateKey!);
            Assert.DoesNotContain(privateKey, stored.EncryptedPrivateKey!);
            Assert.Equal(65, WebEncoders.Base64UrlDecode(stored.PublicKey).Length);
            Assert.Equal(32, WebEncoders.Base64UrlDecode(privateKey).Length);
            var settings = new WebPushSettingsService(db, scope.ServiceProvider.GetRequiredService<IConfiguration>(), protector);
            var effective = await settings.GetEffectiveAsync(stored.OrganizationId, default);
            Assert.True(effective.IsComplete);
            Assert.False(effective.UsesFallback);
            Assert.Equal(privateKey, effective.PrivateKey);
        }
        finally
        {
            paths.Delete();
        }
    }

    /// <summary>Legt ohne gewählte Option keinen VAPID-Datensatz an.</summary>
    [Fact]
    public async Task BootstrapSkipsGenerationWhenNotRequested()
    {
        var paths = new TemporaryDatabase();
        try
        {
            await using var factory = new WebPushBootstrapApplication(paths.DatabasePath, paths.KeysPath, "mailto:admin@example.invalid", false);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login",
                new { email = "admin@example.invalid", password = "ExamplePassword123!", rememberMe = false })).StatusCode);

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            Assert.Empty(await db.OrganizationWebPushSettings.AsNoTracking().ToListAsync());
        }
        finally
        {
            paths.Delete();
        }
    }

    /// <summary>Überschreibt vorhandene VAPID-Einstellungen bei einem erneuten Start mit Bootstrap-Option nicht.</summary>
    [Fact]
    public async Task BootstrapDoesNotOverwriteExistingSettingsOnRestart()
    {
        var paths = new TemporaryDatabase();
        try
        {
            string originalPublicKey;
            await using (var first = new WebPushBootstrapApplication(paths.DatabasePath, paths.KeysPath, "mailto:erste@example.invalid", true))
            {
                using var client = first.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
                Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login",
                    new { email = "admin@example.invalid", password = "ExamplePassword123!", rememberMe = false })).StatusCode);
                using var scope = first.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
                originalPublicKey = (await db.OrganizationWebPushSettings.AsNoTracking().SingleAsync()).PublicKey;
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            await using var second = new WebPushBootstrapApplication(paths.DatabasePath, paths.KeysPath, "mailto:zweite@example.invalid", true);
            using var secondClient = second.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var secondScope = second.Services.CreateScope();
            var secondDb = secondScope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var stored = await secondDb.OrganizationWebPushSettings.AsNoTracking().SingleAsync();
            Assert.Equal(originalPublicKey, stored.PublicKey);
            Assert.Equal("mailto:erste@example.invalid", stored.Subject);
            var protector = secondScope.ServiceProvider.GetRequiredService<IWebPushSettingsProtector>();
            Assert.Equal(32, WebEncoders.Base64UrlDecode(protector.Unprotect(stored.EncryptedPrivateKey!)).Length);
        }
        finally
        {
            paths.Delete();
        }
    }

    /// <summary>Weist eine ungültige VAPID-Kontaktadresse beim Erststart mit Bezug auf den Konfigurationsschlüssel ab.</summary>
    [Fact]
    public async Task BootstrapRejectsInvalidSubject()
    {
        var paths = new TemporaryDatabase();
        try
        {
            await using var factory = new WebPushBootstrapApplication(paths.DatabasePath, paths.KeysPath, "keine-adresse", true);
            var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
            Assert.Contains("Bootstrap:WebPushSubject", exception.ToString());
        }
        finally
        {
            paths.Delete();
        }
    }

    /// <summary>Verwaltet eine temporäre SQLite-Datei samt Data-Protection-Schlüsselordner.</summary>
    private sealed class TemporaryDatabase
    {
        public string DatabasePath { get; } = Path.Combine(Path.GetTempPath(), $"weverein-bootstrap-vapid-{Guid.NewGuid():N}.db");
        public string KeysPath { get; } = Path.Combine(Path.GetTempPath(), $"weverein-bootstrap-keys-{Guid.NewGuid():N}");

        /// <summary>Entfernt Datenbankdateien und Schlüsselordner nach dem Test.</summary>
        public void Delete()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var file = DatabasePath + suffix;
                if (File.Exists(file)) File.Delete(file);
            }
            if (Directory.Exists(KeysPath)) Directory.Delete(KeysPath, recursive: true);
        }
    }

    /// <summary>Startet die Anwendung mit Bootstrap-Konto und konfigurierbarer VAPID-Erzeugung.</summary>
    private sealed class WebPushBootstrapApplication(string databasePath, string keysPath, string subject, bool generate) : WebApplicationFactory<Program>
    {
        /// <summary>Konfiguriert die isolierte Datenbank, den Schlüsselordner und die Bootstrap-VAPID-Werte.</summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            var connectionString = $"Data Source={databasePath};Mode=ReadWriteCreate;Foreign Keys=True";
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Database"] = connectionString,
                    ["Database:ApplyMigrationsOnStartup"] = "true",
                    ["Deployment:DataProtectionKeysPath"] = keysPath,
                    ["Bootstrap:OrganizationName"] = "Testverein",
                    ["Bootstrap:AdministratorEmail"] = "admin@example.invalid",
                    ["Bootstrap:AdministratorPassword"] = "ExamplePassword123!",
                    ["Bootstrap:WebPushGenerateKeyPair"] = generate ? "true" : "false",
                    ["Bootstrap:WebPushSubject"] = subject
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
