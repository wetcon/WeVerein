namespace WeVerein.Api.Services;

/// <summary>Versendet eine vertrauliche Einladung zur Verifikation der Mitgliederadresse.</summary>
public interface IMemberInvitationSender
{
    /// <summary>Sendet einen einmaligen Einladungslink an die ausgewählte Login-Adresse.</summary>
    Task SendAsync(Guid organizationId, string email, string token, CancellationToken cancellationToken);
}
