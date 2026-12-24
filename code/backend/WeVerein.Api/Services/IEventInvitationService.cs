using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Ermittelt den Empfängerkreis und versendet Termineinladungen mit Kalenderanhang.</summary>
public interface IEventInvitationService
{
    /// <summary>Zeigt adressierbare und übersprungene Empfänger, ohne zu versenden.</summary>
    Task<EventInvitationPreviewResponse?> PreviewAsync(
        Guid organizationId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>Versendet die bestätigte Einladung an den ermittelten Empfängerkreis.</summary>
    Task<EventInvitationSendResponse?> SendAsync(
        Guid organizationId, Guid actorId, Guid eventId, bool confirmed, CancellationToken cancellationToken);
}
