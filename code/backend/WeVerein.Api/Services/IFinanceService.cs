using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

public enum BookingError { None, AccountNotFound, InactiveAccount, CurrencyMismatch }

public sealed record BookingResult(FinancialTransactionResponse? Transaction, BookingError Error);

public interface IFinanceService
{
    Task<IReadOnlyList<FinancialAccountResponse>> ListAccountsAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<FinancialAccountResponse?> GetAccountAsync(Guid organizationId, Guid accountId, CancellationToken cancellationToken);
    Task<FinancialAccountResponse> CreateAccountAsync(Guid organizationId, Guid actorId, CreateFinancialAccountRequest request, CancellationToken cancellationToken);
    Task<FinancialAccountResponse?> SetActiveAsync(Guid organizationId, Guid actorId, Guid accountId, bool isActive, CancellationToken cancellationToken);
    Task<FinancialAccountResponse?> UpdateAccountAsync(Guid organizationId, Guid actorId, Guid accountId, UpdateFinancialAccountRequest request, CancellationToken cancellationToken);
    Task<BookingResult> BookAsync(Guid organizationId, Guid actorId, CreateFinancialTransactionRequest request, CancellationToken cancellationToken);
    Task<FinancialTransactionResponse?> GetTransactionAsync(Guid organizationId, Guid transactionId, CancellationToken cancellationToken);
    Task<FinancialTransactionListResponse> ListTransactionsAsync(Guid organizationId, Guid? accountId, int page, int pageSize, CancellationToken cancellationToken);
    Task<FinancialTransactionResponse?> UpdateTransactionAsync(Guid organizationId, Guid actorId, Guid transactionId, UpdateFinancialTransactionRequest request, CancellationToken cancellationToken);
    Task<FinancialReportResponse> ReportAsync(Guid organizationId, DateOnly from, DateOnly to, Guid? accountId, CancellationToken cancellationToken);
}
