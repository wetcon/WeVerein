using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Meldet eine nicht entschlüsselbare gespeicherte Web-Push-Konfiguration.</summary>
public sealed class WebPushConfigurationException(string message) : Exception(message);

/// <summary>Erzeugt neue VAPID-Schlüsselpaare für die Ersteinrichtung ohne externe Werkzeuge.</summary>
public static class WebPushKeyPairGenerator
{
    /// <summary>Erzeugt ein zufälliges P-256-Schlüsselpaar als Base64url-Public-Key mit 65 Byte und Private-Key mit 32 Byte.</summary>
    public static (string PublicKey, string PrivateKey) Generate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = key.ExportParameters(includePrivateParameters: true);
        if (parameters.Q.X is not { Length: 32 } x || parameters.Q.Y is not { Length: 32 } y || parameters.D is not { Length: 32 } d)
            throw new CryptographicException("Das P-256-Schlüsselpaar konnte nicht erzeugt werden.");
        return (WebEncoders.Base64UrlEncode([4, .. x, .. y]), WebEncoders.Base64UrlEncode(d));
    }
}

/// <summary>Schützt den privaten VAPID-Schlüssel außerhalb der Datenbank.</summary>
public interface IWebPushSettingsProtector
{
    /// <summary>Verschlüsselt den privaten Schlüssel für die Speicherung.</summary>
    string Protect(string privateKey);
    /// <summary>Entschlüsselt den privaten Schlüssel für den Versand.</summary>
    string Unprotect(string encryptedPrivateKey);
}

/// <summary>Implementiert den Schlüsselschutz über ASP.NET Data Protection.</summary>
public sealed class DataProtectionWebPushSettingsProtector : IWebPushSettingsProtector
{
    private readonly IDataProtector protector;

    /// <summary>Erstellt einen geschützten Transformator für VAPID-Schlüssel.</summary>
    public DataProtectionWebPushSettingsProtector(IDataProtectionProvider provider) =>
        protector = provider.CreateProtector("WeVerein.WebPushSettings.PrivateKey.v1");

    /// <summary>Verschlüsselt den privaten Schlüssel mit dem Schlüsselbund der Installation.</summary>
    public string Protect(string privateKey) => protector.Protect(privateKey);

    /// <summary>Entschlüsselt den gespeicherten Schlüssel und meldet beschädigte Daten als Konfigurationsfehler.</summary>
    public string Unprotect(string encryptedPrivateKey)
    {
        try { return protector.Unprotect(encryptedPrivateKey); }
        catch (CryptographicException) { throw new WebPushConfigurationException("Der gespeicherte private VAPID-Schlüssel konnte nicht entschlüsselt werden."); }
    }
}

/// <summary>Enthält die effektive VAPID-Konfiguration einer Organisation nur im Speicher.</summary>
public sealed record EffectiveWebPushSettings(string PublicKey, string? PrivateKey, string Subject, bool UsesFallback)
{
    /// <summary>Prüft, ob Kontaktadresse und ein zusammenpassendes Schlüsselpaar vollständig vorliegen.</summary>
    public bool IsComplete =>
        WebPushSettingsService.IsValidSubject(Subject) &&
        WebPushSettingsService.IsValidKeyPair(PublicKey, PrivateKey);
}

/// <summary>Verwaltet die organisationsgebundenen VAPID-Einstellungen für Web Push.</summary>
public interface IWebPushSettingsService
{
    /// <summary>Liefert die Einstellungen mit lesbarem öffentlichem Schlüssel und Status ohne privaten Schlüsselwert.</summary>
    Task<WebPushSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Prüft und speichert die Einstellungen und protokolliert nur geänderte Feldnamen.</summary>
    Task<WebPushSettingsResponse> UpdateAsync(Guid organizationId, Guid actorId, WebPushSettingsUpdateRequest request, CancellationToken cancellationToken);
    /// <summary>Liefert die effektive Konfiguration einschließlich entschlüsseltem privatem Schlüssel nur für den Versand.</summary>
    Task<EffectiveWebPushSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken);
}

/// <summary>Speichert VAPID-Einstellungen mit Data-Protection-verschlüsseltem privatem Schlüssel und nutzt die Serverkonfiguration als Fallback.</summary>
public sealed class WebPushSettingsService(
    WeVereinDbContext db,
    IConfiguration configuration,
    IWebPushSettingsProtector protector) : IWebPushSettingsService
{
    /// <summary>Ermittelt gespeicherte VAPID-Werte oder die Umgebungskonfiguration als Fallback.</summary>
    private async Task<(EffectiveWebPushSettings Effective, bool HasStoredRow)> ResolveAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var stored = await db.OrganizationWebPushSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        if (stored is null)
        {
            var fallbackPrivate = NullIfEmpty(configuration["WebPush:PrivateKey"]);
            return (new EffectiveWebPushSettings(
                (configuration["WebPush:PublicKey"] ?? "").Trim(), fallbackPrivate,
                (configuration["WebPush:Subject"] ?? "").Trim(), true), false);
        }
        var privateKey = stored.EncryptedPrivateKey is null ? null : protector.Unprotect(stored.EncryptedPrivateKey);
        return (new EffectiveWebPushSettings(stored.PublicKey, privateKey, stored.Subject, false), true);
    }

    /// <summary>Liefert den öffentlichen Schlüssel zur Anzeige und ob ein privater Schlüssel gespeichert ist.</summary>
    public async Task<WebPushSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var (effective, hasStoredRow) = await ResolveAsync(organizationId, cancellationToken);
        var simulation = string.Equals(configuration["WebPush:Mode"], "Simulation", StringComparison.Ordinal);
        return new WebPushSettingsResponse(effective.PublicKey, effective.Subject,
            !string.IsNullOrWhiteSpace(effective.PrivateKey), effective.IsComplete, !hasStoredRow, simulation);
    }

    /// <summary>Speichert den öffentlichen und optional einen neuen privaten Schlüssel verschlüsselt und prüft deren Zusammengehörigkeit.</summary>
    public async Task<WebPushSettingsResponse> UpdateAsync(
        Guid organizationId, Guid actorId, WebPushSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        var existing = await db.OrganizationWebPushSettings
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        var fallback = existing is null ? (await ResolveAsync(organizationId, cancellationToken)).Effective : null;
        var publicKey = (request.PublicKey ?? "").Trim();
        var subject = (request.Subject ?? "").Trim();
        if (!IsValidPublicKey(publicKey))
            throw new ArgumentException("Der öffentliche VAPID-Schlüssel muss ein gültiger Base64url-Schlüssel mit 65 Byte sein.");
        if (!IsValidSubject(subject))
            throw new ArgumentException("Die Kontaktadresse muss eine https:-Adresse oder mailto:-Adresse sein (höchstens 500 Zeichen).");
        if (!string.IsNullOrWhiteSpace(request.PrivateKey) && request.ClearPrivateKey)
            throw new ArgumentException("Ein neuer privater Schlüssel kann nicht gleichzeitig entfernt werden.");
        var requestedPrivate = NullIfEmpty(request.PrivateKey);
        string? previousPrivate = null;
        var previousPrivateReadable = true;
        if (existing is null)
        {
            previousPrivate = fallback is { UsesFallback: true } ? fallback.PrivateKey : null;
        }
        else if (existing.EncryptedPrivateKey is not null)
        {
            try { previousPrivate = protector.Unprotect(existing.EncryptedPrivateKey); }
            catch (WebPushConfigurationException) { previousPrivateReadable = false; }
        }
        if (requestedPrivate is null && !request.ClearPrivateKey && !previousPrivateReadable)
            throw new WebPushConfigurationException(
                "Der gespeicherte private VAPID-Schlüssel konnte nicht entschlüsselt werden. Bitte geben Sie ein neues Schlüsselpaar ein oder entfernen Sie den gespeicherten Schlüssel.");
        var privateKey = request.ClearPrivateKey ? null : requestedPrivate ?? previousPrivate;
        if (privateKey is not null)
        {
            if (!IsValidPrivateKey(privateKey))
                throw new ArgumentException("Der private VAPID-Schlüssel muss ein gültiger Base64url-Schlüssel mit 32 Byte sein.");
            if (!IsValidKeyPair(publicKey, privateKey))
                throw new ArgumentException("Der private VAPID-Schlüssel passt nicht zum öffentlichen Schlüssel.");
        }
        var encrypted = privateKey is null ? null : protector.Protect(privateKey);
        var changed = new List<string>();
        if (existing is null)
        {
            existing = new OrganizationWebPushSettings
            {
                OrganizationId = organizationId, PublicKey = publicKey, Subject = subject,
                EncryptedPrivateKey = encrypted, UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actorId
            };
            db.OrganizationWebPushSettings.Add(existing);
            changed.AddRange(["PublicKey", "Subject"]);
            if (encrypted is not null) changed.Add("PrivateKey");
        }
        else
        {
            if (!string.Equals(existing.PublicKey, publicKey, StringComparison.Ordinal)) { existing.PublicKey = publicKey; changed.Add("PublicKey"); }
            if (!string.Equals(existing.Subject, subject, StringComparison.Ordinal)) { existing.Subject = subject; changed.Add("Subject"); }
            if (request.ClearPrivateKey)
            {
                if (existing.EncryptedPrivateKey is not null) changed.Add("PrivateKey");
            }
            else if (requestedPrivate is not null &&
                     (!previousPrivateReadable || !string.Equals(previousPrivate, privateKey, StringComparison.Ordinal)))
            {
                changed.Add("PrivateKey");
            }
            existing.EncryptedPrivateKey = encrypted;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            existing.UpdatedBy = actorId;
        }
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "OrganizationWebPushSettings", EntityId = organizationId, Action = "OrganizationWebPushSettingsUpdated",
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = changed.Count == 0 ? "Web-Push-Einstellungen unverändert" : $"Web-Push-Einstellungen geändert: {string.Join(", ", changed)}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(organizationId, cancellationToken);
    }

    /// <summary>Liefert die effektive Konfiguration mit entschlüsseltem Schlüssel ausschließlich an den Versanddienst.</summary>
    public async Task<EffectiveWebPushSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken) =>
        (await ResolveAsync(organizationId, cancellationToken)).Effective;

    /// <summary>Prüft die Kontaktadresse für VAPID als HTTPS- oder mailto-Adresse.</summary>
    internal static bool IsValidSubject(string? subject) =>
        !string.IsNullOrWhiteSpace(subject) && subject.Trim().Length <= 500 &&
        Uri.TryCreate(subject.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "mailto";

    /// <summary>Prüft die Länge und den unkomprimierten Punkt eines öffentlichen P-256-Schlüssels.</summary>
    internal static bool IsValidPublicKey(string? publicKey)
    {
        if (string.IsNullOrWhiteSpace(publicKey) || publicKey.Trim().Length > 200) return false;
        try
        {
            var bytes = WebEncoders.Base64UrlDecode(publicKey.Trim());
            return bytes.Length == 65 && bytes[0] == 4;
        }
        catch (FormatException) { return false; }
    }

    /// <summary>Prüft die Länge eines Base64url-kodierten privaten P-256-Schlüssels.</summary>
    internal static bool IsValidPrivateKey(string? privateKey)
    {
        if (string.IsNullOrWhiteSpace(privateKey) || privateKey.Trim().Length > 200) return false;
        try { return WebEncoders.Base64UrlDecode(privateKey.Trim()).Length == 32; }
        catch (FormatException) { return false; }
    }

    /// <summary>Prüft Format, Kurvenpunkt und Zusammengehörigkeit des VAPID-Schlüsselpaars.</summary>
    internal static bool IsValidKeyPair(string? publicKey, string? privateKey)
    {
        if (!IsValidPublicKey(publicKey) || !IsValidPrivateKey(privateKey)) return false;
        try
        {
            var publicBytes = WebEncoders.Base64UrlDecode(publicKey!.Trim());
            var privateBytes = WebEncoders.Base64UrlDecode(privateKey!.Trim());
            var point = new ECPoint { X = publicBytes[1..33], Y = publicBytes[33..] };
            var parameters = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = privateBytes, Q = point };
            using var signer = ECDsa.Create(parameters);
            using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = point });
            var sample = new byte[] { 1, 2, 3 };
            var signature = signer.SignData(sample, HashAlgorithmName.SHA256);
            return verifier.VerifyData(sample, signature, HashAlgorithmName.SHA256);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException) { return false; }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
