using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet Abstimmungen für Administrierende mit Termin-Lese- und Schreibrecht.</summary>
[ApiController]
[Authorize(Policy = "MeetingsRead")]
[Route("api/polls")]
public sealed class PollsController(IPollService polls) : ControllerBase
{
    /// <summary>Listet alle Abstimmungen der eigenen Organisation.</summary>
    [HttpGet]
    public async Task<ActionResult<PollListResponse>> List(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return Ok(await polls.GetPollsAsync(organizationId, actorId, cancellationToken));
    }

    /// <summary>Liefert eine Abstimmung mit Optionen und Ergebnissen.</summary>
    [HttpGet("{pollId:guid}")]
    public async Task<ActionResult<PollResponse>> Get(Guid pollId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        var poll = await polls.GetPollAsync(organizationId, actorId, pollId, cancellationToken);
        return poll is null ? NotFound() : Ok(poll);
    }

    /// <summary>Legt eine Abstimmung an.</summary>
    [HttpPost]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<PollResponse>> Create(PollRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var created = await polls.CreatePollAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { pollId = created.PollId }, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Löscht eine Abstimmung samt Stimmen nach ausdrücklicher Bestätigung.</summary>
    [HttpDelete("{pollId:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<IActionResult> Delete(Guid pollId, [FromQuery] bool confirmed, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await polls.DeletePollAsync(organizationId, actorId, pollId, confirmed, cancellationToken) ? NoContent() : NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = exception.Message });
        }
    }

    /// <summary>Ändert eine noch geplante Abstimmung ohne Stimmen.</summary>
    [HttpPatch("{pollId:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<PollResponse>> Update(Guid pollId, PollRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var updated = await polls.UpdatePollAsync(organizationId, actorId, pollId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }
}
