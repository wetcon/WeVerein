using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/fee-plans")]
public sealed class FeePlansController(IFeePlanService feePlanService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<FeePlanListResponse>> GetFeePlans(
        [FromQuery] FeePlanQuery query,
        CancellationToken cancellationToken)
    {
        if (query.Page < 1 || query.PageSize is < 1 or > 100)
        {
            ModelState.AddModelError(nameof(query.Page), "Page must be positive and PageSize must be between 1 and 100.");
            return ValidationProblem(ModelState);
        }

        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }

        var response = await feePlanService.GetFeePlansAsync(organizationId, query, cancellationToken);
        return Ok(response);
    }

    [HttpPost]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<FeePlanResponse>> CreateFeePlan(
        [FromBody] FeePlanRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }

        try
        {
            var response = await feePlanService.CreateFeePlanAsync(organizationId, request, cancellationToken);
            return CreatedAtAction(nameof(GetFeePlan), new { id = response.FeePlanId }, response);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("feePlan", ex.Message);
            return ValidationProblem(ModelState);
        }
    }

    [HttpPatch("{id}")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<FeePlanResponse>> UpdateFeePlan(
        [FromRoute] Guid id,
        [FromBody] FeePlanRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }

        try
        {
            var response = await feePlanService.UpdateFeePlanAsync(organizationId, id, request, cancellationToken);
            return Ok(response);
        }
        catch (InvalidOperationException)
        {
            return NotFound();
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<FeePlanResponse>> GetFeePlan(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }

        var response = await feePlanService.GetFeePlanAsync(organizationId, id, cancellationToken);
        return response is null ? NotFound() : Ok(response);
    }
}
