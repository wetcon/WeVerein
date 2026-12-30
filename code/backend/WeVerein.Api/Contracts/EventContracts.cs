namespace WeVerein.Api.Contracts;

/// <summary>Enthält Titel, Zeitraum und optionale organisatorische Angaben eines Termins.</summary>
public sealed record EventRequest(
    string? Title,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt)
{
    public string? Description { get; init; }
    public Guid? LocationId { get; init; }
    public string? LocationName { get; init; }
    public string? Visibility { get; init; }
    public IReadOnlyList<Guid>? TargetGroupIds { get; init; }
    public int? Capacity { get; init; }
}

/// <summary>Enthält die öffentlichen Eigenschaften eines Termins samt Teilnahmezählern.</summary>
public sealed record EventResponse(
    Guid EventId,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Description,
    Guid? LocationId,
    string? LocationName,
    string Visibility,
    IReadOnlyList<Guid> TargetGroupIds,
    int? Capacity,
    Guid? OrganizerId,
    int ConfirmedCount,
    int DeclinedCount, DateTimeOffset? CancelledAt = null, string? CancellationReason = null);

/// <summary>Fordert die ausdrückliche Bestätigung einer einzelnen Terminabsage an.</summary>
public sealed record CancelEventRequest(bool Confirmed, string? Reason);

/// <summary>Enthält eine Seite der Termine, ihre Gesamtzahl und die Zeitzone der Organisation.</summary>
public sealed record EventListResponse(
    IReadOnlyList<EventResponse> Items,
    int TotalCount,
    string TimeZone);

/// <summary>Beschreibt Filter und Seitengröße einer Terminabfrage.</summary>
public sealed class EventQuery
{
    public string? Search { get; init; }
    public DateTimeOffset? StartsAfter { get; init; }
    public DateTimeOffset? StartsBefore { get; init; }
    /// <summary>Beginn des gesuchten Zeitraums einschließlich.</summary>
    public DateTimeOffset? OverlapsFrom { get; init; }
    /// <summary>Ende des gesuchten Zeitraums ausschließlich.</summary>
    public DateTimeOffset? OverlapsUntil { get; init; }
    public string? Visibility { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

/// <summary>Enthält die Auswahl einer Teilnahmeantwort durch ein Mitglied.</summary>
public sealed record EventParticipationRequest
{
    public Guid? MemberId { get; init; }
    public string? Status { get; init; }
}

/// <summary>Beschreibt eine Teilnahmeantwort mit Mitgliedsname und Zeitpunkt.</summary>
public sealed record EventParticipationResponse(
    Guid EventParticipationId,
    Guid EventId,
    Guid MemberId,
    string MemberName,
    string Status,
    DateTimeOffset RespondedAt);

/// <summary>Enthält die Teilnehmerübersicht eines Termins mit Statusfiltern.</summary>
public sealed record EventParticipationListResponse(
    Guid EventId,
    int? Capacity,
    int ConfirmedCount,
    int DeclinedCount,
    IReadOnlyList<EventParticipationResponse> Items);

/// <summary>Zeigt einem Mitglied einen sichtbaren Termin samt eigener Antwort und Herkunft.</summary>
public sealed record MemberEventResponse(
    Guid EventId,
    string Title,
    string? Description,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? LocationName,
    string? LocationAddress,
    int? Capacity,
    int ConfirmedCount,
    int DeclinedCount,
    string Visibility,
    string? MyStatus,
    string Source, DateTimeOffset? CancelledAt = null, string? CancellationReason = null);

/// <summary>Enthält die erzeugte Kalenderdatei eines Termins für den Download.</summary>
public sealed record MemberCalendarFile(byte[] Content, string FileName);

/// <summary>Enthält die Antwort eines Mitglieds auf einen Termin.</summary>
public sealed record MemberEventParticipationRequest
{
    public string? Status { get; init; }
}

/// <summary>Enthält Name, Adresse und Kapazität eines Ortes.</summary>
public sealed record LocationRequest
{
    public string? Name { get; init; }
    public string? Address { get; init; }
    public int? Capacity { get; init; }
    public bool? IsBookable { get; init; }
    public bool? IsActive { get; init; }
}

/// <summary>Beschreibt einen Ort oder Raum innerhalb der Organisation.</summary>
public sealed record LocationResponse(
    Guid LocationId,
    string Name,
    string? Address,
    int? Capacity,
    bool IsBookable,
    bool IsActive);

/// <summary>Enthält die Kennung und den Namen einer Gruppe für Auswahlfelder.</summary>
public sealed record GroupOptionResponse(Guid GroupId, string Name);
