namespace WeVerein.Api.Domain;

/// <summary>Beschreibt einen Vereinstermin samt Sichtbarkeit, Ort und Kapazität.</summary>
public sealed class Event
{
    public Guid EventId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public Guid? LocationId { get; set; }
    public Location? Location { get; set; }
    public string? LocationText { get; set; }
    public string Visibility { get; set; } = "Internal";
    public string TargetGroupIds { get; set; } = "[]";
    public int? Capacity { get; set; }
    public Guid? OrganizerId { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public Guid Revision { get; set; }
}

/// <summary>Speichert die eindeutige Teilnahmeantwort eines Mitglieds zu einem Termin.</summary>
public sealed class EventParticipation
{
    public Guid EventParticipationId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid EventId { get; set; }
    public Guid MemberId { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset RespondedAt { get; set; }
}

/// <summary>Dokumentiert einen ausgelösten Einladungsversand zu einem Termin.</summary>
public sealed class EventInvitation
{
    public Guid EventInvitationId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid EventId { get; set; }
    public Guid RequestedBy { get; set; }
    public DateTimeOffset InvitedAt { get; set; }
    public int RecipientCount { get; set; }
    public int SkippedCount { get; set; }
    public required string Status { get; set; }
}

/// <summary>Beschreibt einen Ort oder Raum, der mit Terminen verknüpft werden kann.</summary>
public sealed class Location
{
    public Guid LocationId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Address { get; set; }
    public int? Capacity { get; set; }
    public bool IsBookable { get; set; } = true;
    public bool IsActive { get; set; } = true;
}
