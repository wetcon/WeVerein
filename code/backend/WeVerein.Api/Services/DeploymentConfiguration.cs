using System.Net.Mail;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace WeVerein.Api.Services;

/// <summary>Lädt eine extern abgelegte Bereitstellungskonfiguration für den Windows-Dienstbetrieb zusätzlich zur Anwendungskonfiguration.</summary>
public static class DeploymentConfigurationLoader
{
    /// <summary>Lädt die unter `Deployment:ConfigFile` benannte JSON-Datei, sofern ein absoluter, vorhandener Pfad konfiguriert ist.</summary>
    public static void LoadExternalConfiguration(IConfigurationBuilder configurationBuilder, IConfiguration configuration)
    {
        var configuredPath = configuration["Deployment:ConfigFile"];
        if (string.IsNullOrWhiteSpace(configuredPath)) return;
        var path = configuredPath.Trim();
        if (!Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("Deployment:ConfigFile muss als absoluter Pfad angegeben werden.");
        if (!File.Exists(path))
            throw new InvalidOperationException($"Die Bereitstellungskonfiguration wurde nicht gefunden: {path}");
        configurationBuilder.AddJsonFile(path, optional: false, reloadOnChange: false);
    }
}

/// <summary>Registriert die Data-Protection-Dienste und persistiert die Schlüssel, wenn ein externer Schlüsselpfad konfiguriert ist.</summary>
public static class DeploymentServices
{
    /// <summary>Konfiguriert Data Protection mit festem Anwendungsnamen und optionalem Dateisystem-Schlüsselort.</summary>
    public static void ConfigureDataProtection(IServiceCollection services, IConfiguration configuration)
    {
        var dataProtectionBuilder = services.AddDataProtection().SetApplicationName("WeVerein.Api");
        var dataProtectionKeysPath = configuration["Deployment:DataProtectionKeysPath"];
        if (string.IsNullOrWhiteSpace(dataProtectionKeysPath)) return;
        var keysDirectory = dataProtectionKeysPath.Trim();
        Directory.CreateDirectory(keysDirectory);
        dataProtectionBuilder.PersistKeysToFileSystem(new DirectoryInfo(keysDirectory));
    }
}

/// <summary>Prüft die Bereitstellungskonfiguration für Netzwerk-Endpunkte, TLS-Zertifikate, Schlüsselpfade und Datensicherung beim Start.</summary>
public static class DeploymentConfigurationValidator
{
    /// <summary>Mindestgröße des Kestrel-Request-Limits, damit Mehrteil-Uploads einschließlich Auslagenersatz-Belegen möglich bleiben.</summary>
    public const long MinimumRequestBodySizeBytes = 55L * 1024 * 1024;

    /// <summary>Zusätzlicher Puffer über der konfigurierten Dateigröße für Mehrteil- und Formularaufschlag in Bytes.</summary>
    public const long UploadOverheadBytes = 5L * 1024 * 1024;

    /// <summary>Validiert Kestrel-Endpunkte, unterschiedliche Ports und ein ladbares TLS-Zertifikat; liefert ein Zertifikat aus dem Windows-Zertifikatsspeicher zurück.</summary>
    public static X509Certificate2? ValidateNetwork(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var httpUrl = configuration["Kestrel:Endpoints:Http:Url"];
        var httpsUrl = configuration["Kestrel:Endpoints:Https:Url"];
        var httpPort = ParsePort(httpUrl, "Kestrel:Endpoints:Http:Url");
        var httpsPort = ParsePort(httpsUrl, "Kestrel:Endpoints:Https:Url");
        if (httpPort is not null && httpsPort is not null && httpPort == httpsPort)
            throw new InvalidOperationException("HTTP-Port und HTTPS-Port müssen verschieden sein.");
        if (httpsPort is null) return null;

        var thumbprint = configuration["Deployment:TlsCertificate:Thumbprint"];
        if (!string.IsNullOrWhiteSpace(thumbprint))
            return LoadStoreCertificate(configuration, thumbprint);

        var certificatePath = configuration["Kestrel:Endpoints:Https:Certificate:Path"];
        var certificatePassword = configuration["Kestrel:Endpoints:Https:Certificate:Password"];
        if (string.IsNullOrWhiteSpace(certificatePath))
            throw new InvalidOperationException(
                "Bei aktivem HTTPS-Betrieb muss Kestrel:Endpoints:Https:Certificate:Path oder Deployment:TlsCertificate:Thumbprint konfiguriert sein.");
        if (string.IsNullOrWhiteSpace(certificatePassword))
            throw new InvalidOperationException("Bei aktivem HTTPS-Betrieb muss das Zertifikatskennwort konfiguriert sein.");
        var fullPath = Path.IsPathFullyQualified(certificatePath)
            ? certificatePath
            : Path.GetFullPath(Path.Combine(environment.ContentRootPath, certificatePath));
        if (!File.Exists(fullPath))
            throw new InvalidOperationException("Das TLS-Zertifikat wurde nicht gefunden.");
        try
        {
            using var certificate = X509CertificateLoader.LoadPkcs12FromFile(
                fullPath, certificatePassword, X509KeyStorageFlags.EphemeralKeySet);
            if (!certificate.HasPrivateKey)
                throw new InvalidOperationException("Das TLS-Zertifikat enthält keinen privaten Schlüssel.");
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Das TLS-Zertifikat konnte nicht geladen werden. Bitte Pfad und Kennwort prüfen.");
        }
        return null;
    }

    /// <summary>Lädt und prüft ein TLS-Zertifikat anhand von Speicherort, Speichername und Fingerabdruck aus dem Windows-Zertifikatsspeicher.</summary>
    public static X509Certificate2 LoadStoreCertificate(IConfiguration configuration, string thumbprint)
    {
        var normalizedThumbprint = new string(thumbprint.Where(character => !char.IsWhiteSpace(character)).ToArray()).ToUpperInvariant();
        var locationValue = configuration["Deployment:TlsCertificate:Location"] ?? "LocalMachine";
        var storeValue = configuration["Deployment:TlsCertificate:Store"] ?? "My";
        if (!Enum.TryParse<StoreLocation>(locationValue, ignoreCase: true, out var location) ||
            !Enum.TryParse<StoreName>(storeValue, ignoreCase: true, out var storeName))
            throw new InvalidOperationException(
                "Das TLS-Zertifikat konnte nicht geladen werden. Bitte Zertifikatsspeicher und Fingerabdruck prüfen.");
        try
        {
            using var store = new X509Store(storeName, location);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            var certificates = store.Certificates.Find(X509FindType.FindByThumbprint, normalizedThumbprint, validOnly: false);
            var certificate = certificates.Cast<X509Certificate2>()
                .FirstOrDefault(candidate => candidate.HasPrivateKey);
            if (certificate is null)
                throw new InvalidOperationException(
                    "Das TLS-Zertifikat konnte nicht geladen werden. Bitte Zertifikatsspeicher und Fingerabdruck prüfen.");
            return certificate;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                "Das TLS-Zertifikat konnte nicht geladen werden. Bitte Zertifikatsspeicher und Fingerabdruck prüfen.");
        }
    }

    /// <summary>Validiert zusätzliche Dienstparameter wie den absoluten Schlüsselpfad und das konfigurierte Upload-Limit.</summary>
    public static void ValidateDeploymentSettings(IConfiguration configuration)
    {
        var keysPath = configuration["Deployment:DataProtectionKeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath) && !Path.IsPathFullyQualified(keysPath.Trim()))
            throw new InvalidOperationException("Deployment:DataProtectionKeysPath muss als absoluter Pfad angegeben werden.");
        if (configuration.GetValue<long?>("FileStorage:MaxFileSizeBytes") is <= 0)
            throw new InvalidOperationException("FileStorage:MaxFileSizeBytes muss größer als 0 sein.");
        var redirect = configuration["Deployment:RedirectHttpToHttps"];
        if (!string.IsNullOrWhiteSpace(redirect) && !bool.TryParse(redirect, out _))
            throw new InvalidOperationException("Deployment:RedirectHttpToHttps enthält keinen gültigen Wahrheitswert.");
    }

    /// <summary>Berechnet das Kestrel-Request-Limit aus der konfigurierten Dateigröße und einem Mehrteil-Aufschlag.</summary>
    public static long ComputeMaxRequestBodySize(long? maxFileSizeBytes)
    {
        var fileSize = maxFileSizeBytes is > 0 ? maxFileSizeBytes.Value : FileService.DefaultMaximumFileSizeBytes;
        try
        {
            var required = checked(fileSize + UploadOverheadBytes);
            return Math.Max(MinimumRequestBodySizeBytes, required);
        }
        catch (OverflowException)
        {
            throw new InvalidOperationException("FileStorage:MaxFileSizeBytes liegt außerhalb des zulässigen Bereichs.");
        }
    }

    /// <summary>Liest den konfigurierten HTTPS-Port aus dem Kestrel-Endpunkt oder liefert null, wenn kein HTTPS-Endpunkt konfiguriert ist.</summary>
    public static int? GetHttpsPort(IConfiguration configuration)
    {
        var url = configuration["Kestrel:Endpoints:Https:Url"];
        if (string.IsNullOrWhiteSpace(url)) return null;
        return ParsePort(url, "Kestrel:Endpoints:Https:Url");
    }

    /// <summary>Validiert die Werte des appsettings-Abschnitts Backup und benennt ungültige Schlüssel.</summary>
    public static void ValidateBackupSettings(BackupSettings settings)
    {
        if (settings.Schedule is < 1 or > 525600)
            throw new InvalidOperationException("Backup:Schedule muss als ganze Zahl zwischen 1 und 525600 Minuten liegen.");
        if (settings.RetentionPeriod is < 1 or > 36500)
            throw new InvalidOperationException("Backup:RetentionPeriod muss als ganze Zahl zwischen 1 und 36500 Tagen liegen.");
        if (settings.FreeSpaceWarningBytes < 0)
            throw new InvalidOperationException("Backup:FreeSpaceWarningBytes darf nicht negativ sein.");
        if (settings.WorkerIntervalSeconds is < 5 or > 86400)
            throw new InvalidOperationException("Backup:WorkerIntervalSeconds muss als ganze Zahl zwischen 5 und 86400 Sekunden liegen.");
        if (!string.IsNullOrWhiteSpace(settings.NotificationEmail) &&
            (!MailAddress.TryCreate(settings.NotificationEmail.Trim(), out var address) ||
             !string.Equals(address.Address, settings.NotificationEmail.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Backup:NotificationEmail enthält keine gültige E-Mail-Adresse.");
        if (!string.IsNullOrWhiteSpace(settings.TargetPath) && !Path.IsPathFullyQualified(settings.TargetPath.Trim()))
            throw new InvalidOperationException("Backup:TargetPath muss als absoluter Pfad angegeben werden.");
    }

    /// <summary>Bestimmt, ob bei leerer Datenbank ohne Bootstrap-Angaben die lokalen Standardwerte verwendet werden dürfen.</summary>
    public static bool AllowsDevelopmentDefaultBootstrap(IWebHostEnvironment environment, bool enableTestEndpoints) =>
        environment.IsDevelopment() || environment.IsEnvironment("Testing") || enableTestEndpoints;

    /// <summary>Liest einen Port aus einer Kestrel-URL und lehnt ungültige Werte mit Schlüsselnamen ab.</summary>
    private static int? ParsePort(string? configuredUrl, string key)
    {
        if (string.IsNullOrWhiteSpace(configuredUrl)) return null;
        var url = configuredUrl.Trim();
        if (url.Contains("://*:", StringComparison.Ordinal)) url = url.Replace("://*:", "://localhost:", StringComparison.Ordinal);
        if (url.Contains("://+:", StringComparison.Ordinal)) url = url.Replace("://+:", "://localhost:", StringComparison.Ordinal);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Port is < 1 or > 65535)
            throw new InvalidOperationException($"{key} enthält keine gültige URL mit Port zwischen 1 und 65535.");
        return uri.Port;
    }
}
