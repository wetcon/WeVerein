namespace WeVerein.Api.Domain;

public sealed class FinancialTransaction
{
    public Guid TransactionId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid FinancialAccountId { get; set; }
    public DateOnly BookingDate { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public required string Direction { get; set; }
    public string? Purpose { get; set; }
    public required string Status { get; set; }
}
