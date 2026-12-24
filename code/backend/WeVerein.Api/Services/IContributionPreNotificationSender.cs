namespace WeVerein.Api.Services;

/// <summary>Versendet die Vorabinformation für einen SEPA-Beitragslauf an ein zahlendes Mitglied.</summary>
public interface IContributionPreNotificationSender
{
    /// <summary>Stellt die Vorabinformation an die hinterlegte E-Mail-Adresse zu.</summary>
    Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken);
}

/// <summary>Versendet Vorabinformationen über die effektive SMTP-Konfiguration der Organisation.</summary>
public sealed class SmtpContributionPreNotificationSender(IEmailSender emailSender) : IContributionPreNotificationSender
{
    /// <summary>Versendet die Nachricht über den gemeinsamen E-Mail-Versanddienst.</summary>
    public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken) =>
        emailSender.SendAsync(organizationId, recipientEmail, subject, body, cancellationToken);
}

/// <summary>Simuliert im isolierten UI-Teststack den erfolgreichen Versand von Vorabinformationen.</summary>
public sealed class UiTestContributionPreNotificationSender : IContributionPreNotificationSender
{
    /// <summary>Nimmt die Vorabinformation ohne externen SMTP-Server entgegen.</summary>
    public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
