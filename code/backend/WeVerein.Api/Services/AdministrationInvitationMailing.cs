using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Beschreibt den zu versendenden Einladungslink eines Administrationskontos samt Empfänger und Vorlagenbezug.</summary>
public sealed record AdministratorInvitationMailJob(
    Guid OrganizationId,
    Guid AdministratorInvitationId,
    string Email,
    string? FirstName,
    string? LastName,
    string Token,
    DateTimeOffset ExpiresAt);

/// <summary>Versendet Einladungslinks für Administrationskonten und protokolliert jeden Versuch maskiert im Modul administration.</summary>
public sealed class AdministrationInvitationMailer(
    WeVereinDbContext db,
    IEmailSender emailSender,
    ISmtpSettingsService smtpSettings,
    IWebHostEnvironment environment,
    INotificationEmailService? notifications = null)
{
    private const string NotificationType = "AdministrationInvitation";
    private const string MaskedLink = "[Link geschwärzt]";

    /// <summary>Versendet die Einladung über die effektive SMTP-Konfiguration; liefert false und protokolliert den Fehler, wenn der Versand nicht möglich ist.</summary>
    public async Task<bool> SendAsync(AdministratorInvitationMailJob job, CancellationToken cancellationToken)
    {
        var defaultSubject = "Einladung zum Administrationskonto";
        var maskedBody = BuildMessage(MaskedLink, job.ExpiresAt);
        var log = new EmailLog
        {
            EmailLogId = Guid.NewGuid(),
            OrganizationId = job.OrganizationId,
            Recipient = job.Email,
            Subject = defaultSubject,
            SentAt = DateTimeOffset.UtcNow,
            Status = "Sent",
            Module = "administration",
            RelatedEntityType = "AdministratorInvitation",
            RelatedEntityId = job.AdministratorInvitationId,
            Body = maskedBody
        };
        try
        {
            var values = await BuildValuesAsync(job, cancellationToken);
            var maskedValues = new Dictionary<string, string>(values, StringComparer.Ordinal) { ["Link"] = MaskedLink };
            var (logSubject, logBody) = notifications is null
                ? (defaultSubject, maskedBody)
                : await notifications.ResolveAsync(job.OrganizationId, NotificationType, maskedValues,
                    defaultSubject, maskedBody, cancellationToken);
            log.Subject = logSubject;
            log.Body = logBody;

            var link = await BuildLinkAsync(job.OrganizationId, job.Token, cancellationToken);
            values["Link"] = link.ToString();
            var (subject, body) = notifications is null
                ? (defaultSubject, BuildMessage(link.ToString(), job.ExpiresAt))
                : await notifications.ResolveAsync(job.OrganizationId, NotificationType, values,
                    defaultSubject, BuildMessage(link.ToString(), job.ExpiresAt), cancellationToken);
            await emailSender.SendAsync(job.OrganizationId, job.Email, subject, body, cancellationToken);
            db.EmailLogs.Add(log);
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Status = "Failed";
            log.ErrorMessage = exception.Message.Length <= 1000 ? exception.Message : exception.Message[..1000];
            db.EmailLogs.Add(log);
            await db.SaveChangesAsync(cancellationToken);
            return false;
        }
    }

    /// <summary>Ermittelt Organisations- und Personendaten für die Platzhalter der Einladungsmail.</summary>
    private async Task<Dictionary<string, string>> BuildValuesAsync(
        AdministratorInvitationMailJob job, CancellationToken cancellationToken)
    {
        var organizationName = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == job.OrganizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var values = NotificationPlaceholderValues.Create(organizationName, job.Email);
        NotificationPlaceholderValues.SetPerson(values, job.FirstName, job.LastName, null, job.Email,
            displayName: string.Join(" ", new[] { job.FirstName, job.LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part))));
        if (string.IsNullOrWhiteSpace(values["Name"])) values["Name"] = job.Email;
        return values;
    }

    /// <summary>Erzeugt den öffentlichen Einladungslink aus der SMTP-Basis-URL der Organisation.</summary>
    private async Task<Uri> BuildLinkAsync(Guid organizationId, string token, CancellationToken cancellationToken)
    {
        var settings = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        if (!Uri.TryCreate(settings.PublicBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps &&
                !(environment.IsDevelopment() && baseUri.IsLoopback && baseUri.Scheme == Uri.UriSchemeHttp)) ||
            !string.IsNullOrEmpty(baseUri.UserInfo) || !string.IsNullOrEmpty(baseUri.Query) ||
            !string.IsNullOrEmpty(baseUri.Fragment))
            throw new SmtpConfigurationException("Die SMTP-Konfiguration oder die öffentliche HTTPS-Adresse ist unvollständig.");
        return new Uri(baseUri, $"/?invitation={Uri.EscapeDataString(token)}");
    }

    /// <summary>Formatiert den Mailtext der Einladung mit echtem Link beziehungsweise maskiertem Platzhalter.</summary>
    private static string BuildMessage(string link, DateTimeOffset expiresAt) =>
        "Guten Tag,\r\n\r\nSie wurden eingeladen, ein Administrationskonto zu erhalten.\r\n\r\n" +
        $"Öffnen Sie den folgenden einmalig gültigen Link:\r\n{link}\r\n\r\n" +
        $"Der Link ist bis {expiresAt:dd.MM.yyyy} gültig und kann nur einmal verwendet werden.\r\n\r\n" +
        "Wenn Sie keine Einladung erwarten, ignorieren Sie diese Nachricht.";
}
