using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Stellt Termine, Teilnahmen, Orte und die Sichtbarkeitsregeln für Mitglieder bereit.</summary>
public interface IEventService
{
    /// <summary>Sagt genau einen noch laufenden oder zukünftigen Termin ab.</summary>
    Task<bool> CancelAsync(Guid organizationId, Guid actorId, Guid eventId, CancelEventRequest request, CancellationToken ct);
    /// <summary>Löscht einen Termin samt abhängiger Daten nach ausdrücklicher Bestätigung.</summary>
    Task<bool> DeleteEventAsync(Guid organizationId, Guid actorId, Guid eventId, bool confirmed, CancellationToken cancellationToken);
    Task<EventListResponse> GetEventsAsync(Guid organizationId, EventQuery query, CancellationToken cancellationToken);
    Task<EventResponse?> GetEventAsync(Guid organizationId, Guid eventId, CancellationToken cancellationToken);
    Task<EventResponse> CreateEventAsync(Guid organizationId, Guid actorId, EventRequest request, CancellationToken cancellationToken);
    Task<EventResponse?> UpdateEventAsync(Guid organizationId, Guid actorId, Guid eventId, EventRequest request, CancellationToken cancellationToken);
    Task<EventParticipationListResponse?> GetParticipationsAsync(Guid organizationId, Guid eventId, string? status, CancellationToken cancellationToken);
    Task<EventParticipationResponse> SaveParticipationAsync(Guid organizationId, Guid eventId, Guid memberId, string status, Guid? actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<MemberEventResponse>> GetMemberEventsAsync(Guid memberAccountId, CancellationToken cancellationToken);
    Task<MemberCalendarFile?> GetMemberCalendarAsync(Guid memberAccountId, Guid eventId, CancellationToken cancellationToken);
    Task<MemberEventResponse> RespondToEventAsync(Guid memberAccountId, Guid eventId, string status, CancellationToken cancellationToken);
    Task<IReadOnlyList<GroupOptionResponse>> GetGroupsAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LocationResponse>> GetLocationsAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<LocationResponse> CreateLocationAsync(Guid organizationId, Guid actorId, LocationRequest request, CancellationToken cancellationToken);
    Task<LocationResponse?> UpdateLocationAsync(Guid organizationId, Guid actorId, Guid locationId, LocationRequest request, CancellationToken cancellationToken);
}
