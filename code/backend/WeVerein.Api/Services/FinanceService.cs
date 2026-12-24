using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

public sealed class FinanceService(WeVereinDbContext db) : IFinanceService
{
    public async Task<IReadOnlyList<FinancialAccountResponse>> ListAccountsAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.FinancialAccounts.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name).ThenBy(item => item.FinancialAccountId)
            .Select(item => new FinancialAccountResponse(item.FinancialAccountId, item.Name, item.AccountType,
                item.OpeningBalance, item.Currency, item.IsActive)).ToListAsync(cancellationToken);

    public async Task<FinancialAccountResponse?> GetAccountAsync(Guid organizationId, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.FinancialAccountId == accountId, cancellationToken);
        return account is null ? null : ToResponse(account);
    }

    public async Task<FinancialAccountResponse> CreateAccountAsync(
        Guid organizationId, Guid actorId, CreateFinancialAccountRequest request, CancellationToken cancellationToken)
    {
        var account = new FinancialAccount
        {
            FinancialAccountId = Guid.NewGuid(), OrganizationId = organizationId,
            Name = request.Name!.Trim(), AccountType = request.AccountType!,
            OpeningBalance = request.OpeningBalance!.Value, Currency = request.Currency!,
            IsActive = true, Revision = 0
        };
        db.FinancialAccounts.Add(account);
        Audit(organizationId, actorId, account.FinancialAccountId, "FinancialAccount", "FinancialAccountCreated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(account);
    }

    public async Task<FinancialAccountResponse?> SetActiveAsync(
        Guid organizationId, Guid actorId, Guid accountId, bool isActive, CancellationToken cancellationToken)
    {
        var account = await db.FinancialAccounts.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.FinancialAccountId == accountId, cancellationToken);
        if (account is null) return null;
        if (account.IsActive != isActive)
        {
            account.IsActive = isActive;
            account.Revision++;
            Audit(organizationId, actorId, accountId, "FinancialAccount",
                isActive ? "FinancialAccountActivated" : "FinancialAccountDeactivated");
            await db.SaveChangesAsync(cancellationToken);
        }
        return ToResponse(account);
    }

    public async Task<FinancialAccountResponse?> UpdateAccountAsync(
        Guid organizationId, Guid actorId, Guid accountId, UpdateFinancialAccountRequest request, CancellationToken cancellationToken)
    {
        var account = await db.FinancialAccounts.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.FinancialAccountId == accountId, cancellationToken);
        if (account is null) return null;
        
        if (request.Name is not null)
        {
            account.Name = request.Name.Trim();
        }
        
        account.Revision++;
        Audit(organizationId, actorId, accountId, "FinancialAccount", "FinancialAccountUpdated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(account);
    }

    public async Task<BookingResult> BookAsync(
        Guid organizationId, Guid actorId, CreateFinancialTransactionRequest request, CancellationToken cancellationToken)
    {
        var account = await db.FinancialAccounts.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.FinancialAccountId == request.FinancialAccountId,
            cancellationToken);
        if (account is null) return new(null, BookingError.AccountNotFound);
        if (!account.IsActive) return new(null, BookingError.InactiveAccount);
        if (!string.Equals(account.Currency, request.Currency, StringComparison.Ordinal))
            return new(null, BookingError.CurrencyMismatch);

        var transaction = new FinancialTransaction
        {
            TransactionId = Guid.NewGuid(), OrganizationId = organizationId,
            FinancialAccountId = account.FinancialAccountId, BookingDate = request.BookingDate!.Value,
            Amount = request.Amount!.Value, Currency = request.Currency!, Direction = request.Direction!,
            Purpose = string.IsNullOrWhiteSpace(request.Purpose) ? null : request.Purpose.Trim(), Status = "Booked"
        };
        account.Revision++;
        db.FinancialTransactions.Add(transaction);
        Audit(organizationId, actorId, transaction.TransactionId, "Transaction", "TransactionBooked");
        await db.SaveChangesAsync(cancellationToken);
        return new(ToResponse(transaction), BookingError.None);
    }

    public async Task<FinancialTransactionResponse?> GetTransactionAsync(Guid organizationId, Guid transactionId, CancellationToken cancellationToken)
    {
        var transaction = await db.FinancialTransactions.AsNoTracking().SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.TransactionId == transactionId, cancellationToken);
        return transaction is null ? null : ToResponse(transaction);
    }

    public async Task<FinancialTransactionListResponse> ListTransactionsAsync(
        Guid organizationId, Guid? accountId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var transactions = db.FinancialTransactions.AsNoTracking().Where(item => item.OrganizationId == organizationId);
        if (accountId is not null) transactions = transactions.Where(item => item.FinancialAccountId == accountId);
        var total = await transactions.CountAsync(cancellationToken);
        var items = await transactions.OrderByDescending(item => item.BookingDate).ThenBy(item => item.TransactionId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(item => new FinancialTransactionResponse(item.TransactionId, item.FinancialAccountId,
                item.BookingDate, item.Amount, item.Currency, item.Direction, item.Purpose, item.Status))
            .ToListAsync(cancellationToken);
        return new(items, total, page, pageSize);
    }

    public async Task<FinancialTransactionResponse?> UpdateTransactionAsync(
        Guid organizationId, Guid actorId, Guid transactionId, UpdateFinancialTransactionRequest request, CancellationToken cancellationToken)
    {
        var transaction = await db.FinancialTransactions.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.TransactionId == transactionId, cancellationToken);
        if (transaction is null) return null;
        
        if (request.Purpose is not null)
        {
            transaction.Purpose = string.IsNullOrWhiteSpace(request.Purpose) ? null : request.Purpose.Trim();
        }
        
        Audit(organizationId, actorId, transactionId, "Transaction", "TransactionUpdated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(transaction);
    }

    public async Task<FinancialReportResponse> ReportAsync(
        Guid organizationId, DateOnly from, DateOnly to, Guid? accountId, CancellationToken cancellationToken)
    {
        var transactions = db.FinancialTransactions.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.Status == "Booked" &&
            item.BookingDate >= from && item.BookingDate <= to);
        if (accountId is not null) transactions = transactions.Where(item => item.FinancialAccountId == accountId);
        var totals = await transactions.GroupBy(item => item.Currency)
            .OrderBy(group => group.Key)
            .Select(group => new FinancialReportCurrency(
                group.Key,
                group.Sum(item => item.Direction == "Income" ? item.Amount : 0m),
                group.Sum(item => item.Direction == "Expense" ? item.Amount : 0m)))
            .ToListAsync(cancellationToken);
        return new FinancialReportResponse(from, to, totals);
    }

    private static FinancialAccountResponse ToResponse(FinancialAccount account) =>
        new(account.FinancialAccountId, account.Name, account.AccountType, account.OpeningBalance, account.Currency, account.IsActive);

    private static FinancialTransactionResponse ToResponse(FinancialTransaction item) =>
        new(item.TransactionId, item.FinancialAccountId, item.BookingDate, item.Amount, item.Currency, item.Direction, item.Purpose, item.Status);

    private void Audit(Guid organizationId, Guid actorId, Guid entityId, string entityType, string action) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = entityType, EntityId = entityId, Action = action,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = action
        });
}
