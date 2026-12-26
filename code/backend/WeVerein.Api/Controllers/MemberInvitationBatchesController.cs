using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt Vorschau, Start, Abruf und Wiederholung von Massen-Einladungen zum Mitgliederzugang bereit.</summary>
[ApiController]
[Authorize(Policy = "MembersWrite")]
[Authorize(Policy = "AdministrationWrite")]
[Route("api/member-access")]
public sealed class MemberInvitationBatchesController(
    IMemberInvitationBatchService batches,
    ILogger<MemberInvitationBatchesController> logger) : ControllerBase
{
    /// <summary>Liefert eine Vorschau der Empfänger und übersprungenen Mitglieder für eine Auswahl.</summary>
    [HttpPost("invitations/preview")]
    public async Task<ActionResult<MemberInvitationPreviewResponse>> Preview(
        MemberInvitationSelectionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return Ok(await batches.PreviewAsync(organizationId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Startet nach Bestätigung einen Massen-Einladungslauf im Hintergrund.</summary>
    [HttpPost("invitation-batches")]
    public async Task<ActionResult<MemberInvitationBatchResponse>> Start(
        MemberInvitationBatchCreateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await batches.StartAsync(organizationId, actorId, request, cancellationToken);
            return StatusCode(StatusCodes.Status202Accepted, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (MemberInvitationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        catch (SmtpConfigurationException exception)
        {
            logger.LogWarning("Massen-Einladung nicht gestartet: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: exception.Message);
        }
    }

    /// <summary>Listet die Einladungsläufe der eigenen Organisation absteigend nach Erstellungszeitpunkt.</summary>
    [HttpGet("invitation-batches")]
    public async Task<ActionResult<IReadOnlyList<MemberInvitationBatchResponse>>> List(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await batches.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert einen Einladungslauf samt Ergebnis je Empfänger aus der eigenen Organisation.</summary>
    [HttpGet("invitation-batches/{batchId:guid}")]
    public async Task<ActionResult<MemberInvitationBatchDetailResponse>> Get(Guid batchId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var result = await batches.GetAsync(organizationId, batchId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Startet nach Bestätigung einen neuen Lauf für die fehlgeschlagenen Empfänger eines Laufs.</summary>
    [HttpPost("invitation-batches/{batchId:guid}/retry-failed")]
    public async Task<ActionResult<MemberInvitationBatchResponse>> RetryFailed(
        Guid batchId, MemberInvitationBatchRetryRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await batches.RetryFailedAsync(organizationId, actorId, batchId, request, cancellationToken);
            return result is null ? NotFound() : StatusCode(StatusCodes.Status202Accepted, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (MemberInvitationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        catch (SmtpConfigurationException exception)
        {
            logger.LogWarning("Erneuter Massen-Einladungslauf nicht gestartet: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: exception.Message);
        }
    }
}
