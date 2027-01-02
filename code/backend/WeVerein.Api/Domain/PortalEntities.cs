namespace WeVerein.Api.Domain;

/// <summary>Speichert die persönlichen Portal-Einstellungen eines Mitglieds.</summary>
public sealed class PortalPreference
{
    public Guid PortalPreferenceId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public string NotificationSettings { get; set; } = "{\"email\":true}";
    public string VisibleProfileFields { get; set; } = "[\"phone\",\"mobile\",\"address\"]";
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Dokumentiert einen Selbstbedienungsantrag eines Mitglieds samt Entscheidung.</summary>
public sealed class MemberRequest
{
    public Guid MemberRequestId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public required string RequestType { get; set; }
    public string Payload { get; set; } = "{}";
    public DateTimeOffset SubmittedAt { get; set; }
    public string Status { get; set; } = "Open";
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? DecisionNote { get; set; }
}

/// <summary>Speichert einen unveränderlichen Beleg eines Auslagenersatz-Antrags mit Aufbewahrungsfrist.</summary>
public sealed class MemberRequestAttachment
{
    public Guid MemberRequestAttachmentId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? MemberRequestId { get; set; }
    public required string FileName { get; set; }
    public required string MimeType { get; set; }
    public long SizeBytes { get; set; }
    public required byte[] Content { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateOnly? RetainUntil { get; set; }
}
