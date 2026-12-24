namespace WeVerein.Api.Domain;

public sealed class FeePlan
{
    public Guid FeePlanId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public required string BillingInterval { get; set; }
    public string? ProrationRule { get; set; }
    public bool IsActive { get; set; }
}
