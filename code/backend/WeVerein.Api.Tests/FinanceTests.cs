using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

public sealed class FinanceTests
{
    [Fact]
    public async Task AccountRequiresNameAndType()
    {
        await using var db = CreateDatabase();
        var (accounts, _) = Controllers(db, Guid.NewGuid(), Guid.NewGuid());
        var result = await accounts.Create(new CreateFinancialAccountRequest { OpeningBalance = 0, Currency = "EUR" }, CancellationToken.None);
        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value).Errors;
        Assert.Contains(nameof(CreateFinancialAccountRequest.Name), errors.Keys);
        Assert.Contains(nameof(CreateFinancialAccountRequest.AccountType), errors.Keys);
        Assert.Empty(await db.FinancialAccounts.ToListAsync());
    }

    [Fact]
    public async Task InactiveAccountRetainsHistoryAndRejectsNewBookings()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var (accounts, transactions) = Controllers(db, organizationId, actorId);
        var account = await CreateAccount(accounts);
        var booked = await transactions.Book(Booking(account.FinancialAccountId, "EUR"), CancellationToken.None);
        var transaction = Assert.IsType<FinancialTransactionResponse>(Assert.IsType<CreatedAtActionResult>(booked.Result).Value);
        Assert.Equal("Income", transaction.Direction);
        Assert.Equal("Booked", transaction.Status);
        await accounts.SetActive(account.FinancialAccountId, new SetFinancialAccountActiveRequest { IsActive = false }, CancellationToken.None);

        var rejected = await transactions.Book(Booking(account.FinancialAccountId, "EUR"), CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(rejected.Result);
        var history = await transactions.List(account.FinancialAccountId, cancellationToken: CancellationToken.None);
        var response = Assert.IsType<FinancialTransactionListResponse>(Assert.IsType<OkObjectResult>(history.Result).Value);
        Assert.Equal(transaction.TransactionId, Assert.Single(response.Items).TransactionId);
        Assert.Contains(await db.AuditEntries.ToListAsync(), entry =>
            entry.Action == "TransactionBooked" && entry.EntityId == transaction.TransactionId && entry.AdministratorId == actorId);
    }

    [Fact]
    public async Task RejectsWrongCurrencyAndForeignAccount()
    {
        await using var db = CreateDatabase();
        var (accounts, transactions) = Controllers(db, Guid.NewGuid(), Guid.NewGuid());
        var account = await CreateAccount(accounts);
        var wrongCurrency = await transactions.Book(Booking(account.FinancialAccountId, "USD"), CancellationToken.None);
        var (_, otherTransactions) = Controllers(db, Guid.NewGuid(), Guid.NewGuid());
        var foreignAccount = await otherTransactions.Book(Booking(account.FinancialAccountId, "EUR"), CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(wrongCurrency.Result);
        Assert.IsType<NotFoundResult>(foreignAccount.Result);
        Assert.Empty(await db.FinancialTransactions.ToListAsync());
    }

    [Fact]
    public async Task RejectsInvalidBookingBeforePersisting()
    {
        await using var db = CreateDatabase();
        var (_, transactions) = Controllers(db, Guid.NewGuid(), Guid.NewGuid());
        var result = await transactions.Book(new CreateFinancialTransactionRequest
        {
            Amount = 0, Currency = "EUR", Direction = "Income"
        }, CancellationToken.None);
        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value).Errors;
        Assert.Contains(nameof(CreateFinancialTransactionRequest.FinancialAccountId), errors.Keys);
        Assert.Contains(nameof(CreateFinancialTransactionRequest.BookingDate), errors.Keys);
        Assert.Contains(nameof(CreateFinancialTransactionRequest.Amount), errors.Keys);
        Assert.Empty(await db.FinancialTransactions.ToListAsync());
    }

    [Fact]
    public async Task ReportIncludesOnlyBookedTransactionsInTheRequestedOrganizationAndPeriod()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var firstDay = new DateOnly(2026, 1, 1);
        db.FinancialTransactions.AddRange(
            Transaction(organizationId, accountId, firstDay, "EUR", "Income", 20m, "Booked"),
            Transaction(organizationId, accountId, firstDay.AddDays(1), "EUR", "Expense", 7m, "Booked"),
            Transaction(organizationId, accountId, firstDay, "USD", "Income", 5m, "Booked"),
            Transaction(organizationId, accountId, firstDay, "EUR", "Income", 99m, "Draft"),
            Transaction(organizationId, accountId, firstDay.AddDays(-1), "EUR", "Income", 99m, "Booked"),
            Transaction(Guid.NewGuid(), accountId, firstDay, "EUR", "Income", 99m, "Booked"));
        await db.SaveChangesAsync();

        var report = await new FinanceService(db).ReportAsync(
            organizationId, firstDay, firstDay.AddDays(1), accountId, CancellationToken.None);

        Assert.Equal(2, report.Currencies.Count);
        Assert.Equal(new FinancialReportCurrency("EUR", 20m, 7m), report.Currencies[0]);
        Assert.Equal(new FinancialReportCurrency("USD", 5m, 0m), report.Currencies[1]);
    }

    private static FinancialTransaction Transaction(Guid organizationId, Guid accountId, DateOnly date,
        string currency, string direction, decimal amount, string status) =>
        new()
        {
            TransactionId = Guid.NewGuid(), OrganizationId = organizationId, FinancialAccountId = accountId,
            BookingDate = date, Currency = currency, Direction = direction, Amount = amount, Status = status
        };

    private static CreateFinancialTransactionRequest Booking(Guid accountId, string currency) =>
        new() { FinancialAccountId = accountId, BookingDate = new DateOnly(2026, 1, 1), Amount = 12.34m, Currency = currency, Direction = "Income" };

    private static async Task<FinancialAccountResponse> CreateAccount(FinancialAccountsController controller)
    {
        var result = await controller.Create(
            new CreateFinancialAccountRequest { Name = "Kasse", AccountType = "Cash", OpeningBalance = 0, Currency = "EUR" },
            CancellationToken.None);
        return Assert.IsType<FinancialAccountResponse>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static (FinancialAccountsController Accounts, FinancialTransactionsController Transactions) Controllers(
        WeVereinDbContext db, Guid organizationId, Guid actorId)
    {
        var identity = new ClaimsIdentity(
            [new Claim("organization_id", organizationId.ToString()), new Claim(ClaimTypes.NameIdentifier, actorId.ToString())], "test");
        var context = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } };
        var service = new FinanceService(db);
        return (new FinancialAccountsController(service) { ControllerContext = context },
            new FinancialTransactionsController(service) { ControllerContext = context });
    }
}
