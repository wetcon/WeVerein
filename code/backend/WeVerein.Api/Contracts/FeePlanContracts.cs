namespace WeVerein.Api.Contracts;

public sealed record FeePlanRequest(
    string Name,
    decimal Amount,
    string Currency,
    string BillingInterval,
    string? ProrationRule,
    bool IsActive);

public sealed record FeePlanResponse(
    Guid FeePlanId,
    string Name,
    decimal Amount,
    string Currency,
    string BillingInterval,
    string? ProrationRule,
    bool IsActive);

public sealed record FeePlanListResponse(
    IReadOnlyList<FeePlanResponse> Items,
    int TotalCount);

public sealed class FeePlanQuery
{
    public bool? IsActive { get; init; }
    public string? Search { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}
