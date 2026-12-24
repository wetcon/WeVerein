namespace WeVerein.Api.Contracts;

public sealed record EmailLogRequest(
    string Recipient,
    string Subject,
    string Status,
    string Module,
    string? RelatedEntityType,
    Guid? RelatedEntityId,
    string? Body,
    string? ErrorMessage = null);

public sealed record EmailLogResponse(
    Guid EmailLogId,
    string Recipient,
    string Subject,
    DateTimeOffset SentAt,
    string Status,
    string Module,
    string? RelatedEntityType,
    Guid? RelatedEntityId,
    string? Body,
    string? ErrorMessage = null);

public sealed record EmailLogListResponse(
    IReadOnlyList<EmailLogResponse> Items,
    int TotalCount);

public sealed class EmailLogQuery
{
    public string? Module { get; init; }
    public string? Status { get; init; }
    public string? Recipient { get; init; }
    public DateTimeOffset? SentAfter { get; init; }
    public DateTimeOffset? SentBefore { get; init; }
    public string SortDirection { get; init; } = "desc";
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}
