using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Versendet Einladungen über die effektive SMTP-Konfiguration der Organisation.</summary>
public sealed class SmtpMemberInvitationSender(
    IEmailSender emailSender,
    ISmtpSettingsService smtpSettings,
    IWebHostEnvironment environment,
    WeVereinDbContext db,
    INotificationEmailService? notifications = null) : IMemberInvitationSender
{
    /// <summary>Sendet einen Verifikationslink, dessen Ursprung ausschließlich aus der gespeicherten Konfiguration stammt.</summary>
    public async Task SendAsync(Guid organizationId, string email, string token, CancellationToken cancellationToken)
    {
        var settings = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        var baseUrl = settings.PublicBaseUrl;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new SmtpConfigurationException("Die SMTP-Konfiguration oder die öffentliche HTTPS-Adresse ist unvollständig.");
        var link = new Uri(uri, "/#mitgliedseinladung=" + Uri.EscapeDataString(token));
        var defaultSubject = "Einladung zum Mitgliederzugang";
        var defaultBody = $"Sie wurden zu einem persönlichen Mitgliederzugang eingeladen.\n\nÖffnen Sie den folgenden einmalig gültigen Link:\n{link}\n\nWenn Sie keine Einladung erwarten, ignorieren Sie diese Nachricht.";
        var organizationName = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var values = NotificationPlaceholderValues.Create(organizationName, email);
        var normalized = email.Trim().ToUpperInvariant();
        var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.NormalizedEmail == normalized, cancellationToken);
        if (account is not null)
        {
            var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == account.MemberId, cancellationToken);
            if (member is not null) NotificationPlaceholderValues.SetMember(values, member);
        }
        values["E-Mail"] = email;
        if (string.IsNullOrWhiteSpace(values["Name"])) values["Name"] = email;
        values["Link"] = link.ToString();
        var (subject, body) = notifications is null
            ? (defaultSubject, defaultBody)
            : await notifications.ResolveAsync(organizationId, "MemberInvitation", values,
                defaultSubject, defaultBody, cancellationToken);
        await emailSender.SendAsync(organizationId, email, subject, body, cancellationToken);
    }
}
