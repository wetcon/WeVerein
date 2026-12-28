using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt die organisationsgebundene VAPID-Konfiguration ohne Rückgabe des privaten Schlüssels bereit.</summary>
[ApiController]
[Authorize]
[Route("api/organization/web-push-settings")]
public sealed class OrganizationWebPushSettingsController(IWebPushSettingsService settings) : ControllerBase
{
    /// <summary>Liefert den öffentlichen Schlüssel, die Kontaktadresse und ob ein privater Schlüssel gespeichert ist.</summary>
    [HttpGet]
    [Authorize(Policy = "AdministrationRead")]
    public async Task<ActionResult<WebPushSettingsResponse>> Get(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId)) return Forbid();
        try { return Ok(await settings.GetAsync(organizationId, cancellationToken)); }
        catch (WebPushConfigurationException exception)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: exception.Message);
        }
    }

    /// <summary>Prüft und speichert die VAPID-Konfiguration; der private Schlüssel wird nur verschlüsselt abgelegt.</summary>
    [HttpPut]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<WebPushSettingsResponse>> Update(
        WebPushSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return Ok(await settings.UpdateAsync(organizationId, actorId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request.PrivateKey), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (WebPushConfigurationException exception)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: exception.Message);
        }
    }
}
