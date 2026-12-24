using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "FinanceRead")]
[Route("api/transactions")]
public sealed class FinancialTransactionsController(IFinanceService finance) : ControllerBase
{
    /// <summary>Lists transactions, optionally restricted to an account.</summary>
    [HttpGet]
    public async Task<ActionResult<FinancialTransactionListResponse>> List(
        [FromQuery] Guid? accountId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
        {
            ModelState.AddModelError(nameof(page), "Page must be positive and PageSize must be between 1 and 100.");
            return ValidationProblem(ModelState);
        }
        return Ok(await finance.ListTransactionsAsync(organizationId, accountId, page, pageSize, cancellationToken));
    }

    /// <summary>Gets one posted transaction.</summary>
    [HttpGet("{transactionId:guid}")]
    public async Task<ActionResult<FinancialTransactionResponse>> Get(Guid transactionId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var transaction = await finance.GetTransactionAsync(organizationId, transactionId, cancellationToken);
        return transaction is null ? NotFound() : Ok(transaction);
    }

    /// <summary>Books an immutable income or expense on an active account.</summary>
    [HttpPost]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<FinancialTransactionResponse>> Book(
        CreateFinancialTransactionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.FinancialAccountId is null || request.FinancialAccountId == Guid.Empty)
            ModelState.AddModelError(nameof(request.FinancialAccountId), "FinancialAccountId is required.");
        if (request.BookingDate is null) ModelState.AddModelError(nameof(request.BookingDate), "BookingDate is required.");
        if (request.Amount is null || request.Amount <= 0 || !FinanceValidation.IsSupportedAmount(request.Amount.Value))
            ModelState.AddModelError(nameof(request.Amount), "Amount must be positive and have at most eight decimal places.");
        if (!FinanceValidation.IsCurrency(request.Currency))
            ModelState.AddModelError(nameof(request.Currency), "Currency must be a three-letter uppercase currency code.");
        if (request.Direction is not ("Income" or "Expense"))
            ModelState.AddModelError(nameof(request.Direction), "Direction must be Income or Expense.");
        if (request.Purpose?.Length > 1000)
            ModelState.AddModelError(nameof(request.Purpose), "Purpose cannot exceed 1000 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        try
        {
            var result = await finance.BookAsync(organizationId, actorId, request, cancellationToken);
            if (result.Error == BookingError.AccountNotFound) return NotFound();
            if (result.Error == BookingError.InactiveAccount || result.Error == BookingError.CurrencyMismatch)
            {
                var title = result.Error == BookingError.InactiveAccount
                    ? "The financial account is inactive."
                    : "The transaction currency differs from the account currency.";
                return Conflict(new ProblemDetails { Status = 409, Title = title });
            }
            if (result.Transaction is null) throw new InvalidOperationException("Booking succeeded without a transaction.");
            return CreatedAtAction(nameof(Get), new { transactionId = result.Transaction.TransactionId }, result.Transaction);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = "The account changed concurrently. Retry the request." });
        }
    }

    /// <summary>Partially updates a financial transaction.</summary>
    [HttpPatch("{transactionId:guid}")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<FinancialTransactionResponse>> Update(
        Guid transactionId, UpdateFinancialTransactionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.Purpose is not null && request.Purpose.Length > 1000)
            ModelState.AddModelError(nameof(request.Purpose), "Purpose cannot exceed 1000 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var transaction = await finance.UpdateTransactionAsync(organizationId, actorId, transactionId, request, cancellationToken);
        return transaction is null ? NotFound() : Ok(transaction);
    }
}
