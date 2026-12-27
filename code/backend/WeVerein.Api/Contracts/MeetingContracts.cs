namespace WeVerein.Api.Contracts;

/// <summary>Titel, Zeit und optionale Sichtbarkeit einer neuen Sitzung samt zugrunde liegendem Termin.</summary>
public sealed record CreateMeetingRequest
{
    public string? Title { get; init; }
    public DateTimeOffset? StartsAt { get; init; }
    public DateTimeOffset? EndsAt { get; init; }
    public string? Description { get; init; }
    public string? Visibility { get; init; }
    public IReadOnlyList<Guid>? TargetGroupIds { get; init; }
    public Guid? LocationId { get; init; }
    public string? LocationName { get; init; }
    public int? Capacity { get; init; }
}

/// <summary>Teilweise Änderungen an einer Sitzung.</summary>
public sealed record UpdateMeetingRequest
{
    public string? Status { get; init; }
    public string? Minutes { get; init; }
    public string? Title { get; init; }
    public DateTimeOffset? StartsAt { get; init; }
    public DateTimeOffset? EndsAt { get; init; }
    public string? Description { get; init; }
    public string? Visibility { get; init; }
    public IReadOnlyList<Guid>? TargetGroupIds { get; init; }
    public Guid? LocationId { get; init; }
    public string? LocationName { get; init; }
    public int? Capacity { get; init; }
    public bool ClearLocation { get; init; }
    public bool ClearCapacity { get; init; }
    public string? VideoMeetingUrl { get; init; }
    public bool ClearVideoMeetingUrl { get; init; }
}

/// <summary>Aktualisiert das Protokoll einer Sitzung.</summary>
public sealed record UpdateMeetingResolutionsRequest
{
    public string? Minutes { get; init; }
}

/// <summary>Die vollständige Tagesordnung in der gewünschten Reihenfolge.</summary>
public sealed record UpdateMeetingAgendaRequest
{
    public IReadOnlyList<string?>? Items { get; init; }
    public IReadOnlyList<MeetingAgendaEntryRequest?>? Entries { get; init; }
}

/// <summary>Behält beim Ersetzen der Tagesordnung die Kennung eines bestehenden Punktes bei.</summary>
public sealed record MeetingAgendaEntryRequest
{
    public Guid? AgendaItemId { get; init; }
    public string? Title { get; init; }
}

/// <summary>Gemeinsame Änderung von allgemeinem Protokolltext, TOP-Texten und Beschlüssen.</summary>
public sealed record UpdateMeetingMinutesRequest
{
    public string? Minutes { get; init; }
    public IReadOnlyList<MeetingMinutesItemRequest?>? Items { get; init; }
    public IReadOnlyList<MeetingMinutesResolutionRequest?>? Resolutions { get; init; }
}

/// <summary>Setzt den Protokolltext eines Tagesordnungspunkts.</summary>
public sealed record MeetingMinutesItemRequest
{
    public Guid AgendaItemId { get; init; }
    public string? Minutes { get; init; }
}

/// <summary>Legt einen Beschluss im Abschnitt an, ändert ihn oder entfernt ihn.</summary>
public sealed record MeetingMinutesResolutionRequest
{
    public Guid? ResolutionId { get; init; }
    public Guid? AgendaItemId { get; init; }
    public string? Text { get; init; }
    public string? Result { get; init; }
    public bool Remove { get; init; }
}

/// <summary>Legt einen Beschluss einer Sitzung an oder ändert ihn.</summary>
public sealed record ResolutionRequest
{
    public string? Text { get; init; }
    public string? Result { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }
    public Guid? AgendaItemId { get; init; }
}

/// <summary>Beschreibt einen Beschluss samt Ergebnis und Beschlusszeitpunkt.</summary>
public sealed record ResolutionResponse(
    Guid ResolutionId,
    Guid MeetingId,
    string Text,
    string Result,
    DateTimeOffset DecidedAt,
    Guid? AgendaItemId = null);

/// <summary>Beschreibt einen Tagesordnungspunkt samt stabiler Kennung und Protokolltext.</summary>
public sealed record MeetingAgendaItemResponse(
    Guid AgendaItemId,
    string Title,
    int SortOrder,
    string? Minutes);

/// <summary>Beschreibt eine Sitzungsanlage ohne Dateiinhalte.</summary>
public sealed record MeetingAttachmentResponse(
    Guid MeetingAttachmentId,
    Guid MeetingId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

/// <summary>Enthält den abrufbaren Inhalt einer Sitzungsanlage.</summary>
public sealed record MeetingAttachmentContent(
    Guid MeetingAttachmentId,
    Guid MeetingId,
    string FileName,
    string ContentType,
    byte[] Data);

/// <summary>Enthält den erzeugten PDF-Inhalt und den vorgeschlagenen Dateinamen eines Sitzungsprotokolls.</summary>
public sealed record MeetingPdfContent(
    string FileName,
    byte[] Data);

/// <summary>Enthält die administrativen Angaben einer Sitzung mit Tagesordnung, Protokoll, Beschlüssen und Anlagen.</summary>
public sealed record MeetingResponse(
    Guid MeetingId,
    Guid EventId,
    string Title,
    string? Description,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    Guid? LocationId,
    string? LocationName,
    string Visibility,
    IReadOnlyList<Guid> TargetGroupIds,
    IReadOnlyList<string> Agenda,
    string? Minutes,
    string Status,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<ResolutionResponse> Resolutions,
    IReadOnlyList<MeetingAttachmentResponse> Attachments,
    string? VideoMeetingUrl = null,
    IReadOnlyList<MeetingAgendaItemResponse>? AgendaItems = null);

/// <summary>Enthält eine Seite der Sitzungen, ihre Gesamtzahl und die Zeitzone der Organisation.</summary>
public sealed record MeetingListResponse(
    IReadOnlyList<MeetingResponse> Items,
    int TotalCount,
    int Page,
    int PageSize,
    string TimeZone);
