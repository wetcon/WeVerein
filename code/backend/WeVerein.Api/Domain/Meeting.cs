namespace WeVerein.Api.Domain;

/// <summary>Beschreibt eine Sitzung mit Tagesordnung, Protokoll und Veröffentlichungsstatus.</summary>
public sealed class Meeting
{
    public Guid MeetingId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid EventId { get; set; }
    public Event Event { get; set; } = null!;
    public required string Agenda { get; set; }
    public string? Minutes { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? VideoMeetingUrl { get; set; }
}

/// <summary>Dokumentiert einen Beschluss einer Sitzung mit Text, Ergebnis und Beschlusszeitpunkt.</summary>
public sealed class Resolution
{
    public Guid ResolutionId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MeetingId { get; set; }
    public Guid? AgendaItemId { get; set; }
    public required string Text { get; set; }
    public required string Result { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

/// <summary>Beschreibt einen geordneten Tagesordnungspunkt mit stabilem Bezug und eigenem Protokolltext.</summary>
public sealed class MeetingAgendaItem
{
    public Guid AgendaItemId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MeetingId { get; set; }
    public required string Title { get; set; }
    public int SortOrder { get; set; }
    public string? Minutes { get; set; }
}

/// <summary>Speichert eine Sitzungsanlage als Datei für die freigegebene Zielgruppe.</summary>
public sealed class MeetingAttachment
{
    public Guid MeetingAttachmentId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MeetingId { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public byte[] FileData { get; set; } = [];
    public DateTimeOffset UploadedAt { get; set; }
    public Guid UploadedBy { get; set; }
}
