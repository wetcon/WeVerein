using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Schützt das SMTP-Passwort mit authentifizierter Verschlüsselung außerhalb der Datenbank.</summary>
public interface ISmtpSettingsProtector
{
    /// <summary>Verschlüsselt ein SMTP-Passwort für die Speicherung.</summary>
    string Protect(string password);
    /// <summary>Entschlüsselt ein gespeichertes SMTP-Passwort für den Versand.</summary>
    string Unprotect(string encryptedPassword);
}

/// <summary>Implementiert den Passwortschutz über ASP.NET Data Protection.</summary>
public sealed class DataProtectionSmtpSettingsProtector : ISmtpSettingsProtector
{
    private readonly IDataProtector protector;

    /// <summary>Erstellt einen geschützten Transformator für SMTP-Passwörter.</summary>
    public DataProtectionSmtpSettingsProtector(IDataProtectionProvider dataProtectionProvider)
    {
        protector = dataProtectionProvider.CreateProtector("WeVerein.SmtpSettings.Password.v1");
    }

    /// <summary>Verschlüsselt das Passwort mit dem Data-Protection-Schlüsselring.</summary>
    public string Protect(string password) => protector.Protect(password);

    /// <summary>Entschlüsselt das gespeicherte Passwort; beschädigte Daten werden als Konfigurationsfehler gemeldet.</summary>
    public string Unprotect(string encryptedPassword)
    {
        try { return protector.Unprotect(encryptedPassword); }
        catch (CryptographicException) { throw new SmtpConfigurationException("Das gespeicherte SMTP-Passwort konnte nicht entschlüsselt werden."); }
    }
}

/// <summary>Enthält die effektive SMTP-Konfiguration einer Organisation inklusive entschlüsseltem Passwort nur im Speicher.</summary>
public sealed record EffectiveSmtpSettings(
    string Host,
    int Port,
    string From,
    string PublicBaseUrl,
    string? Username,
    string? Password,
    bool UsesFallback)
{
    /// <summary>Prüft, ob Host, Port, Absenderadresse und öffentliche Basis-URL gültig gesetzt sind.</summary>
    public bool IsComplete() =>
        !string.IsNullOrWhiteSpace(Host) && Host.Length <= 255 &&
        Port is >= 1 and <= 65535 &&
        MailAddress.TryCreate(From, out var fromAddress) && fromAddress.Address == From && From.Length <= 320 &&
        Uri.TryCreate(PublicBaseUrl, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
        PublicBaseUrl.Length <= 500 &&
        (!string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password));
}

/// <summary>Verwaltet die organisationsgebundenen SMTP-Einstellungen mit verschlüsseltem Passwort und Fallback-Konfiguration.</summary>
public interface ISmtpSettingsService
{
    /// <summary>Liefert die gespeicherten oder als Fallback geltenden SMTP-Einstellungen ohne Passwort.</summary>
    Task<SmtpSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Speichert geänderte SMTP-Einstellungen und protokolliert nur Feldnamen ohne Zugangsdaten.</summary>
    Task<SmtpSettingsResponse> UpdateAsync(Guid organizationId, Guid actorId, SmtpSettingsUpdateRequest request, CancellationToken cancellationToken);
    /// <summary>Liefert die effektive SMTP-Konfiguration für den Versand innerhalb der Anwendung.</summary>
    Task<EffectiveSmtpSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken);
}

/// <summary>Speichert und liest organisationsgebundene SMTP-Einstellungen mit Data-Protection-verschlüsseltem Passwort.</summary>
public sealed class SmtpSettingsService(
    WeVereinDbContext db,
    IConfiguration configuration,
    ISmtpSettingsProtector protector) : ISmtpSettingsService
{
    /// <summary>Ermittelt gespeicherte Einstellungen oder die Konfiguration aus Umgebungsvariablen als Fallback.</summary>
    private async Task<(EffectiveSmtpSettings Effective, bool HasStoredRow)> ResolveAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var stored = await db.OrganizationSmtpSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        var fallbackHost = configuration["Smtp:Host"] ?? "";
        var fallbackPort = configuration.GetValue<int?>("Smtp:Port") ?? 587;
        var fallbackFrom = configuration["Smtp:From"] ?? "";
        var fallbackBaseUrl = configuration["Smtp:PublicBaseUrl"] ?? "";
        var fallbackUsername = configuration["Smtp:Username"];
        var fallbackPassword = configuration["Smtp:Password"];
        if (stored is null)
            return (new EffectiveSmtpSettings(fallbackHost.Trim(), fallbackPort, fallbackFrom.Trim(), fallbackBaseUrl.Trim(),
                NullIfEmpty(fallbackUsername), NullIfEmpty(fallbackPassword), true), false);
        var password = stored.EncryptedPassword is null ? null : protector.Unprotect(stored.EncryptedPassword);
        return (new EffectiveSmtpSettings(stored.Host, stored.Port, stored.From, stored.PublicBaseUrl,
            stored.Username, password, false), true);
    }

    /// <summary>Liefert die Einstellungen ohne Passwort und gibt nur an, ob ein Passwort gesetzt ist.</summary>
    public async Task<SmtpSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var (effective, hasStoredRow) = await ResolveAsync(organizationId, cancellationToken);
        return new SmtpSettingsResponse(effective.Host, effective.Port, effective.From, effective.PublicBaseUrl,
            effective.Username, !string.IsNullOrWhiteSpace(effective.Password), effective.IsComplete(), !hasStoredRow);
    }

    /// <summary>Speichert die Einstellungen, verschlüsselt ein neues Passwort und protokolliert keine Zugangsdaten.</summary>
    public async Task<SmtpSettingsResponse> UpdateAsync(
        Guid organizationId, Guid actorId, SmtpSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        var existing = await db.OrganizationSmtpSettings.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId, cancellationToken);
        EffectiveSmtpSettings? fallback = null;
        if (existing is null)
        {
            fallback = (await ResolveAsync(organizationId, cancellationToken)).Effective;
        }
        var encrypted = existing?.EncryptedPassword;
        if (request.ClearPassword) encrypted = null;
        else if (!string.IsNullOrWhiteSpace(request.Password)) encrypted = protector.Protect(request.Password);
        else if (existing is null && fallback is { UsesFallback: true } && !string.IsNullOrWhiteSpace(fallback.Password))
            encrypted = protector.Protect(fallback.Password);
        var username = NullIfEmpty(request.Username);
        if (username is not null && string.IsNullOrWhiteSpace(encrypted))
            throw new ArgumentException("Für einen SMTP-Benutzernamen ist ein Passwort erforderlich.");
        var changed = new List<string>();
        var host = request.Host!.Trim();
        var from = request.From!.Trim();
        var baseUrl = request.PublicBaseUrl!.Trim().TrimEnd('/');
        var port = request.Port ?? 587;
        if (existing is null)
        {
            existing = new OrganizationSmtpSettings
            {
                OrganizationId = organizationId, Host = host, Port = port, From = from,
                PublicBaseUrl = baseUrl, Username = username, EncryptedPassword = encrypted,
                UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actorId
            };
            db.OrganizationSmtpSettings.Add(existing);
            changed.AddRange(new[] { "Host", "Port", "From", "PublicBaseUrl" });
            if (username is not null) changed.Add("Username");
            if (encrypted is not null) changed.Add("Password");
        }
        else
        {
            if (!string.Equals(existing.Host, host, StringComparison.Ordinal)) { existing.Host = host; changed.Add("Host"); }
            if (existing.Port != port) { existing.Port = port; changed.Add("Port"); }
            if (!string.Equals(existing.From, from, StringComparison.Ordinal)) { existing.From = from; changed.Add("From"); }
            if (!string.Equals(existing.PublicBaseUrl, baseUrl, StringComparison.Ordinal)) { existing.PublicBaseUrl = baseUrl; changed.Add("PublicBaseUrl"); }
            if (!string.Equals(existing.Username, username, StringComparison.Ordinal)) { existing.Username = username; changed.Add("Username"); }
            if (!string.Equals(existing.EncryptedPassword, encrypted, StringComparison.Ordinal)) { changed.Add("Password"); existing.EncryptedPassword = encrypted; }
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            existing.UpdatedBy = actorId;
        }
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "OrganizationSmtpSettings", EntityId = organizationId, Action = "OrganizationSmtpSettingsUpdated",
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = changed.Count == 0 ? "SMTP-Einstellungen unverändert" : $"SMTP-Einstellungen geändert: {string.Join(", ", changed)}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(organizationId, cancellationToken);
    }

    /// <summary>Liefert die effektive Konfiguration mit entschlüsseltem Passwort ausschließlich für den Versand.</summary>
    public async Task<EffectiveSmtpSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken) =>
        (await ResolveAsync(organizationId, cancellationToken)).Effective;

    internal static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Beschreibt einen Dateianhang einer ausgehenden E-Mail.</summary>
public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content);

/// <summary>Versendet eine einfache Klartext-E-Mail für eine Organisation.</summary>
public interface IEmailSender
{
    /// <summary>Sendet Betreff und Klartexttext an einen Empfänger.</summary>
    Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken);

    /// <summary>Sendet Betreff, Klartexttext und optionale Anhänge an einen Empfänger.</summary>
    async Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
        IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken) =>
        await SendAsync(organizationId, recipientEmail, subject, body, cancellationToken);
}

/// <summary>Versendet Nachrichten über den effektiven SMTP-Server der Organisation per STARTTLS.</summary>
public sealed class SmtpEmailSender(ISmtpSettingsService smtpSettings) : IEmailSender
{
    /// <summary>Prüft die effektive SMTP-Konfiguration und versendet die Nachricht ohne Anhänge.</summary>
    public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken) =>
        SendAsync(organizationId, recipientEmail, subject, body, [], cancellationToken);

    /// <summary>Prüft die effektive SMTP-Konfiguration und versendet die Nachricht mit Anhängen.</summary>
    public async Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
        IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken)
    {
        var effective = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        if (string.IsNullOrWhiteSpace(effective.Host) || !MailAddress.TryCreate(effective.From, out var fromAddress) ||
            !MailAddress.TryCreate(recipientEmail, out var recipient) || effective.Port is < 1 or > 65535)
            throw new SmtpConfigurationException("Die SMTP-Konfiguration ist unvollständig.");
        using var message = new MailMessage(fromAddress, recipient) { Subject = subject, Body = body };
        foreach (var attachment in attachments)
        {
            var stream = new MemoryStream(attachment.Content, writable: false);
            message.Attachments.Add(new Attachment(stream, attachment.FileName, attachment.ContentType));
        }
        using var client = new SmtpClient(effective.Host, effective.Port) { EnableSsl = true };
        if (!string.IsNullOrWhiteSpace(effective.Username))
        {
            if (string.IsNullOrWhiteSpace(effective.Password)) throw new SmtpConfigurationException("Das SMTP-Passwort fehlt.");
            client.Credentials = new NetworkCredential(effective.Username, effective.Password);
        }
        await client.SendMailAsync(message, cancellationToken);
    }
}

/// <summary>Nimmt im isolierten UI-Teststack Nachrichten ohne externen SMTP-Server entgegen.</summary>
public sealed class UiTestEmailSender : IEmailSender
{
    private readonly List<UiTestEmailMessage> sent = [];

    /// <summary>Erfasst die im Test versendeten Nachrichten ohne Netzwerkzugriff.</summary>
    public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken) =>
        SendAsync(organizationId, recipientEmail, subject, body, [], cancellationToken);

    /// <summary>Erfasst die im Test versendeten Nachrichten samt Anhängen ohne Netzwerkzugriff.</summary>
    public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
        IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (sent) sent.Add(new UiTestEmailMessage(organizationId, recipientEmail, subject, body, attachments.ToArray()));
        return Task.CompletedTask;
    }

    /// <summary>Liefert eine Kopie der erfassten Testnachrichten.</summary>
    public IReadOnlyList<UiTestEmailMessage> Snapshot() { lock (sent) return sent.ToArray(); }

    /// <summary>Entfernt alle erfassten Testnachrichten beim Datenbank-Reset.</summary>
    public void Clear() { lock (sent) sent.Clear(); }
}

/// <summary>Beschreibt eine im UI-Teststack erfasste E-Mail samt optionalen Anhängen.</summary>
public sealed record UiTestEmailMessage(
    Guid OrganizationId,
    string Recipient,
    string Subject,
    string Body,
    IReadOnlyList<EmailAttachment>? Attachments = null);
