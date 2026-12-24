using System.Net.Mail;

namespace WeVerein.Api.Services;

/// <summary>Versendet Einladungen über die effektive SMTP-Konfiguration der Organisation.</summary>
public sealed class SmtpMemberInvitationSender(IEmailSender emailSender, ISmtpSettingsService smtpSettings, IWebHostEnvironment environment) : IMemberInvitationSender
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
        var body = $"Sie wurden zu einem persönlichen Mitgliederzugang eingeladen.\n\nÖffnen Sie den folgenden einmalig gültigen Link:\n{link}\n\nWenn Sie keine Einladung erwarten, ignorieren Sie diese Nachricht.";
        await emailSender.SendAsync(organizationId, email, "Einladung zum Mitgliederzugang", body, cancellationToken);
    }
}
