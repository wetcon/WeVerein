using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "AuditRead")]
[Route("api/audit-entries")]
public sealed class AuditEntriesController(IAuditEntryService auditEntryService) : ControllerBase
{
    /// <summary>Returns the current organization's audit log.</summary>
    [HttpGet]
    [ProducesResponseType<AuditEntryListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AuditEntryListResponse>> GetEntries(
        [FromQuery] AuditEntryQuery query,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId) ||
            organizationId == Guid.Empty)
        {
            return Forbid();
        }

        if (query.Page < 1)
        {
            ModelState.AddModelError(nameof(query.Page), "Page must be greater than zero.");
        }

        if (query.PageSize is < 1 or > 100)
        {
            ModelState.AddModelError(nameof(query.PageSize), "PageSize must be between 1 and 100.");
        }
        else if (query.Page > 0 && (long)(query.Page - 1) * query.PageSize > int.MaxValue)
        {
            ModelState.AddModelError(nameof(query.Page), "The requested page is too large.");
        }

        if (query.From is { } from && query.To is { } to && from > to)
        {
            ModelState.AddModelError(nameof(query.To), "To must not be earlier than From.");
        }

        if (query.EntityType?.Length > 100)
        {
            ModelState.AddModelError(nameof(query.EntityType), "EntityType cannot exceed 100 characters.");
        }

        if (query.Action?.Length > 100)
        {
            ModelState.AddModelError(nameof(query.Action), "Action cannot exceed 100 characters.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await auditEntryService.GetEntriesAsync(organizationId, query, cancellationToken));
    }
}
