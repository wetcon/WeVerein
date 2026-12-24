namespace WeVerein.Api.Contracts;

/// <summary>Fields for creating a financial account.</summary>
public sealed record CreateFinancialAccountRequest
{
    public string? Name { get; init; }
    public string? AccountType { get; init; }
    public decimal? OpeningBalance { get; init; }
    public string? Currency { get; init; }
}

/// <summary>Fields for updating a financial account.</summary>
public sealed record UpdateFinancialAccountRequest
{
    public string? Name { get; init; }
}

/// <summary>A financial account and its opening balance.</summary>
public sealed record FinancialAccountResponse(
    Guid FinancialAccountId, string Name, string AccountType, decimal OpeningBalance, string Currency, bool IsActive);

/// <summary>Changes whether an account may accept new bookings.</summary>
public sealed record SetFinancialAccountActiveRequest
{
    public bool? IsActive { get; init; }
}

/// <summary>Fields for a new immutable posted transaction.</summary>
public sealed record CreateFinancialTransactionRequest
{
    public Guid? FinancialAccountId { get; init; }
    public DateOnly? BookingDate { get; init; }
    public decimal? Amount { get; init; }
    public string? Currency { get; init; }
    public string? Direction { get; init; }
    public string? Purpose { get; init; }
}

/// <summary>Fields for updating a financial transaction.</summary>
public sealed record UpdateFinancialTransactionRequest
{
    public string? Purpose { get; init; }
}

/// <summary>A posted financial transaction.</summary>
public sealed record FinancialTransactionResponse(
    Guid TransactionId, Guid FinancialAccountId, DateOnly BookingDate, decimal Amount,
    string Currency, string Direction, string? Purpose, string Status);

/// <summary>A page of transactions.</summary>
public sealed record FinancialTransactionListResponse(
    IReadOnlyList<FinancialTransactionResponse> Items, int TotalCount, int Page, int PageSize);

/// <summary>Income and expenses for one currency.</summary>
public sealed record FinancialReportCurrency(string Currency, decimal Income, decimal Expense);

/// <summary>Booked transaction totals for a date range, separated by currency.</summary>
public sealed record FinancialReportResponse(
    DateOnly From, DateOnly To, IReadOnlyList<FinancialReportCurrency> Currencies);
