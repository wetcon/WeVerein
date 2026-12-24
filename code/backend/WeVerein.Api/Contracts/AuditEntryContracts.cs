namespace WeVerein.Api.Contracts;

/// <summary>Filter and pagination options for an audit log query.</summary>
public sealed record AuditEntryQuery
{
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public string? EntityType { get; init; }
    public string? Action { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

/// <summary>An immutable record of an action on a business entity.</summary>
public sealed record AuditEntryResponse(
    Guid AuditEntryId,
    Guid ActorId,
    string Action,
    string EntityType,
    Guid EntityId,
    DateTimeOffset OccurredAt,
    string ChangeSummary);

/// <summary>A page of audit log entries and the filtered total.</summary>
public sealed record AuditEntryListResponse(
    IReadOnlyList<AuditEntryResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);
