using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "FinanceRead")]
[Route("api/financial-reports")]
public sealed class FinancialReportsController(IFinanceService finance) : ControllerBase
{
    /// <summary>Summarizes posted income and expenses per currency in an inclusive date range.</summary>
    [HttpGet]
    public async Task<ActionResult<FinancialReportResponse>> Get(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? accountId,
        CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        if (from is null) ModelState.AddModelError(nameof(from), "From is required.");
        if (to is null) ModelState.AddModelError(nameof(to), "To is required.");
        if (from is not null && to is not null && from > to)
            ModelState.AddModelError(nameof(to), "To cannot be earlier than From.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        return Ok(await finance.ReportAsync(organizationId, from!.Value, to!.Value, accountId, cancellationToken));
    }
}
