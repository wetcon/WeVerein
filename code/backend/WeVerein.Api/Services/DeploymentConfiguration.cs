using System.Net.Mail;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace WeVerein.Api.Services;

/// <summary>Prüft die Bereitstellungskonfiguration für Netzwerk-Endpunkte, TLS-Zertifikate und Datensicherung beim Start.</summary>
public static class DeploymentConfigurationValidator
{
    /// <summary>Validiert Kestrel-Endpunkte, unterschiedliche Ports und ein ladbares TLS-Zertifikat bei aktivem HTTPS.</summary>
    public static void ValidateNetwork(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var httpUrl = configuration["Kestrel:Endpoints:Http:Url"];
        var httpsUrl = configuration["Kestrel:Endpoints:Https:Url"];
        var httpPort = ParsePort(httpUrl, "Kestrel:Endpoints:Http:Url");
        var httpsPort = ParsePort(httpsUrl, "Kestrel:Endpoints:Https:Url");
        if (httpPort is not null && httpsPort is not null && httpPort == httpsPort)
            throw new InvalidOperationException("HTTP-Port und HTTPS-Port müssen verschieden sein.");
        if (httpsPort is null) return;
        var certificatePath = configuration["Kestrel:Endpoints:Https:Certificate:Path"];
        var certificatePassword = configuration["Kestrel:Endpoints:Https:Certificate:Password"];
        if (string.IsNullOrWhiteSpace(certificatePath))
            throw new InvalidOperationException("Bei aktivem HTTPS-Betrieb muss Kestrel:Endpoints:Https:Certificate:Path konfiguriert sein.");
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
