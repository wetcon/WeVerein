using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "FinanceRead")]
[Route("api/financial-accounts")]
public sealed class FinancialAccountsController(IFinanceService finance) : ControllerBase
{
    /// <summary>Lists financial accounts, including inactive accounts.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FinancialAccountResponse>>> List(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await finance.ListAccountsAsync(organizationId, cancellationToken));
    }

    /// <summary>Gets one financial account.</summary>
    [HttpGet("{accountId:guid}")]
    public async Task<ActionResult<FinancialAccountResponse>> Get(Guid accountId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var account = await finance.GetAccountAsync(organizationId, accountId, cancellationToken);
        return account is null ? NotFound() : Ok(account);
    }

    /// <summary>Creates a financial account.</summary>
    [HttpPost]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<FinancialAccountResponse>> Create(
        CreateFinancialAccountRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200)
            ModelState.AddModelError(nameof(request.Name), "A name of at most 200 characters is required.");
        if (request.AccountType is not ("Cash" or "Bank"))
            ModelState.AddModelError(nameof(request.AccountType), "AccountType must be Cash or Bank.");
        if (request.OpeningBalance is null || !FinanceValidation.IsSupportedAmount(request.OpeningBalance.Value))
            ModelState.AddModelError(nameof(request.OpeningBalance), "OpeningBalance must be a supported decimal amount.");
        if (!FinanceValidation.IsCurrency(request.Currency))
            ModelState.AddModelError(nameof(request.Currency), "Currency must be a three-letter uppercase currency code.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var account = await finance.CreateAccountAsync(organizationId, actorId, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { accountId = account.FinancialAccountId }, account);
    }

    /// <summary>Activates or deactivates an account without deleting its history.</summary>
    [HttpPut("{accountId:guid}/active")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<FinancialAccountResponse>> SetActive(
        Guid accountId, SetFinancialAccountActiveRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.IsActive is null)
        {
            ModelState.AddModelError(nameof(request.IsActive), "IsActive is required.");
            return ValidationProblem(ModelState);
        }
        try
        {
            var account = await finance.SetActiveAsync(organizationId, actorId, accountId, request.IsActive.Value, cancellationToken);
            return account is null ? NotFound() : Ok(account);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = "The account changed concurrently. Retry the request." });
        }
    }

    /// <summary>Partially updates a financial account.</summary>
    [HttpPatch("{accountId:guid}")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<FinancialAccountResponse>> Update(
        Guid accountId, UpdateFinancialAccountRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.Name is not null && (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200))
            ModelState.AddModelError(nameof(request.Name), "Name must be non-empty and at most 200 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var account = await finance.UpdateAccountAsync(organizationId, actorId, accountId, request, cancellationToken);
            return account is null ? NotFound() : Ok(account);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = "The account changed concurrently. Retry the request." });
        }
    }
}

internal static class FinanceValidation
{
    private const decimal MaximumAmount = 99999999999999999999.99999999m;
    public static bool IsSupportedAmount(decimal value) =>
        value >= -MaximumAmount && value <= MaximumAmount && decimal.Round(value, 8) == value;

    public static bool IsCurrency(string? value) =>
        value is { Length: 3 } && value.All(character => character is >= 'A' and <= 'Z');
}
