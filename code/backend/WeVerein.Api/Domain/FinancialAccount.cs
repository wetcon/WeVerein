namespace WeVerein.Api.Domain;

public sealed class FinancialAccount
{
    public Guid FinancialAccountId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string AccountType { get; set; }
    public decimal OpeningBalance { get; set; }
    public required string Currency { get; set; }
    public bool IsActive { get; set; }
    public long Revision { get; set; }
}
