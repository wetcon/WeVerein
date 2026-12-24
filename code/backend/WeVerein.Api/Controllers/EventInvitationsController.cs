using System.Net.Mail;
using System.Net.Sockets;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Ermöglicht Vorschau und bestätigten Versand von Termineinladungen.</summary>
[ApiController]
[Authorize(Policy = "MeetingsRead")]
[Route("api/events")]
public sealed class EventInvitationsController(
    IEventInvitationService invitations,
    ILogger<EventInvitationsController> logger) : ControllerBase
{
    /// <summary>Zeigt Empfängerkreis und übersprungene Mitglieder vor dem Versand.</summary>
    [HttpGet("{eventId:guid}/invitation-preview")]
    public async Task<ActionResult<EventInvitationPreviewResponse>> Preview(
        Guid eventId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        try
        {
            var preview = await invitations.PreviewAsync(organizationId, eventId, cancellationToken);
            return preview is null ? NotFound() : Ok(preview);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(eventId), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Versendet die bestätigte Einladung an den abgeleiteten Empfängerkreis.</summary>
    [HttpPost("{eventId:guid}/invitations")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<EventInvitationSendResponse>> Send(
        Guid eventId, EventInvitationRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!request.Confirmed)
            ModelState.AddModelError(nameof(request.Confirmed), "Der Versand muss ausdrücklich bestätigt werden.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var result = await invitations.SendAsync(organizationId, actorId, eventId, request.Confirmed, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (SmtpConfigurationException exception)
        {
            logger.LogWarning("Termineinladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die SMTP-Konfiguration ist unvollständig.");
        }
        catch (SmtpException exception)
        {
            logger.LogWarning("Termineinladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die Einladung konnte nicht versendet werden.");
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            logger.LogWarning("Termineinladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die Verbindung zum SMTP-Server ist fehlgeschlagen.");
        }
    }
}
