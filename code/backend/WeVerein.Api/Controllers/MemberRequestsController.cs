using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet die Entscheidung über Selbstbedienungsanträge der Mitglieder.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/member-requests")]
public sealed class MemberRequestsController(IMemberPortalService portal) : ControllerBase
{
    /// <summary>Listet Anträge der Organisation optional nach Status und Mitglied gefiltert.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MemberRequestResponse>>> List(
        [FromQuery] string? status, [FromQuery] Guid? memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        try
        {
            return Ok(await portal.ListRequestsAsync(organizationId, status, memberId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(status), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liefert einen Beleg eines Antrags der eigenen Organisation für berechtigte Administrierende.</summary>
    [HttpGet("{requestId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Attachment(
        Guid requestId, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var content = await portal.GetRequestAttachmentAsync(organizationId, requestId, attachmentId, cancellationToken);
        if (content is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Disposition"] =
            $"inline; filename*=UTF-8''{Uri.EscapeDataString(content.FileName)}";
        return File(content.Data, content.MimeType);
    }

    /// <summary>Entscheidet über einen offenen Antrag und wendet genehmigte Datenänderungen an.</summary>
    [HttpPost("{requestId:guid}/decision")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<MemberRequestResponse>> Decide(
        Guid requestId, MemberRequestDecisionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.Decision is not ("Approved" or "Rejected"))
            ModelState.AddModelError(nameof(request.Decision), "Decision must be Approved or Rejected.");
        if (request.Note?.Length > 1000)
            ModelState.AddModelError(nameof(request.Note), "Note cannot exceed 1000 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var result = await portal.DecideRequestAsync(organizationId, actorId, requestId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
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
