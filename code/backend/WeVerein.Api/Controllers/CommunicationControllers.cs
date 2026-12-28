using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt die organisationsgebundenen SMTP-Einstellungen ohne Rückgabe des Passworts bereit.</summary>
[ApiController]
[Authorize]
[Route("api/organization/smtp-settings")]
public sealed class OrganizationSmtpSettingsController(
    ISmtpSettingsService smtpSettings,
    IWebHostEnvironment environment) : ControllerBase
{
    /// <summary>Liefert die SMTP-Einstellungen mit Passwortstatus, aber ohne Passwortwert.</summary>
    [HttpGet]
    [Authorize(Policy = "AdministrationRead")]
    public async Task<ActionResult<SmtpSettingsResponse>> Get(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId)) return Forbid();
        try
        {
            return Ok(await smtpSettings.GetAsync(organizationId, cancellationToken));
        }
        catch (SmtpConfigurationException exception)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: exception.Message);
        }
    }

    /// <summary>Prüft und speichert die SMTP-Einstellungen; ein Passwort wird nur verschlüsselt persistiert.</summary>
    [HttpPut]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<SmtpSettingsResponse>> Update(SmtpSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Validate(request, out var normalizedPublicBaseUrl);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var response = await smtpSettings.UpdateAsync(organizationId, actorId, new SmtpSettingsUpdateRequest
            {
                Host = request.Host!.Trim(), Port = request.Port, From = request.From!.Trim(),
                PublicBaseUrl = normalizedPublicBaseUrl, Username = SmtpSettingsService.NullIfEmpty(request.Username),
                Password = request.Password, ClearPassword = request.ClearPassword
            }, cancellationToken);
            return Ok(response);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request.Password), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    private void Validate(SmtpSettingsUpdateRequest request, out string normalizedPublicBaseUrl)
    {
        normalizedPublicBaseUrl = (request.PublicBaseUrl ?? "").Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(request.Host) || request.Host.Trim().Length > 255)
            ModelState.AddModelError(nameof(request.Host), "Host is required and cannot exceed 255 characters.");
        if (request.Port is < 1 or > 65535)
            ModelState.AddModelError(nameof(request.Port), "Port must be between 1 and 65535.");
        if (string.IsNullOrWhiteSpace(request.From) || request.From.Trim().Length > 320 ||
            !new EmailAddressAttribute().IsValid(request.From.Trim()))
            ModelState.AddModelError(nameof(request.From), "From must be a valid email address.");
        var baseUrlValid = Uri.TryCreate(normalizedPublicBaseUrl, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps ||
             (environment.IsDevelopment() && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) &&
            string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
            normalizedPublicBaseUrl.Length <= 500;
        if (!baseUrlValid)
            ModelState.AddModelError(nameof(request.PublicBaseUrl), "PublicBaseUrl must be an absolute HTTPS address without credentials, query or fragment.");
        if (request.Username?.Trim().Length > 255)
            ModelState.AddModelError(nameof(request.Username), "Username cannot exceed 255 characters.");
        if (request.Password?.Length > 500)
            ModelState.AddModelError(nameof(request.Password), "Password cannot exceed 500 characters.");
    }
}

/// <summary>Verwaltet E-Mail-Vorlagen samt Platzhalterprüfung und Vorschau.</summary>
[ApiController]
[Authorize(Policy = "CommunicationsRead")]
[Route("api/email-templates")]
public sealed class EmailTemplatesController(IEmailTemplateService templates) : ControllerBase
{
    /// <summary>Listet die Vorlagen der eigenen Organisation.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<EmailTemplateResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await templates.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert eine einzelne Vorlage der eigenen Organisation.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EmailTemplateResponse>> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        var item = await templates.GetAsync(organizationId, id, cancellationToken);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Legt eine Vorlage nach serverseitiger Prüfung an.</summary>
    [HttpPost]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<EmailTemplateResponse>> Create(EmailTemplateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var created = await templates.CreateAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { id = created.EmailTemplateId }, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Ändert eine Vorlage nach serverseitiger Prüfung.</summary>
    [HttpPatch("{id:guid}")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<EmailTemplateResponse>> Update(Guid id, EmailTemplateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var updated = await templates.UpdateAsync(organizationId, actorId, id, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Löscht eine nicht referenzierte Vorlage.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return await templates.DeleteAsync(organizationId, actorId, id, cancellationToken) ? NoContent() : NotFound(); }
        catch (ArgumentException exception) { return Conflict(new ProblemDetails { Status = 409, Title = exception.Message }); }
    }

    /// <summary>Renderer eine Vorlage mit Beispieldaten, ohne zu speichern oder zu versenden.</summary>
    [HttpPost("preview")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<EmailTemplatePreviewResponse>> Preview(EmailTemplatePreviewRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        try { return Ok(await templates.PreviewAsync(organizationId, request, cancellationToken)); }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) && organizationId != Guid.Empty;
}

/// <summary>Verwaltet Vorlagenzuordnungen für Systembenachrichtigungen samt Vorschau.</summary>
[ApiController]
[Authorize(Policy = "CommunicationsRead")]
[Route("api/notification-email-templates")]
public sealed class NotificationEmailTemplatesController(INotificationEmailService notifications) : ControllerBase
{
    /// <summary>Liefert den Katalog der Benachrichtigungsarten samt aktueller Vorlagenzuordnung.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<NotificationEmailTemplateResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await notifications.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Ordnet einer Benachrichtigungsart eine Vorlage zu oder entfernt die Zuordnung.</summary>
    [HttpPut("{notificationType}")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<NotificationEmailTemplateResponse>> Assign(string notificationType,
        NotificationEmailTemplateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return Ok(await notifications.AssignAsync(organizationId, actorId, notificationType, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Zeigt die Vorschau der zugeordneten Vorlage oder des Standardtexts ohne Versand.</summary>
    [HttpPost("{notificationType}/preview")]
    public async Task<ActionResult<NotificationEmailPreviewResponse>> Preview(string notificationType,
        CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        try
        {
            return Ok(await notifications.PreviewAsync(organizationId, notificationType, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(notificationType), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) && organizationId != Guid.Empty;
}

/// <summary>Verwaltet Serien-E-Mails, Vorschau, Versand und Wiederholung fehlgeschlagener Empfänger.</summary>
[ApiController]
[Authorize(Policy = "CommunicationsRead")]
[Route("api/email-campaigns")]
public sealed class EmailCampaignsController(IEmailCampaignService campaigns) : ControllerBase
{
    /// <summary>Listet die Kampagnen der eigenen Organisation.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<EmailCampaignResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await campaigns.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert eine Kampagne der eigenen Organisation.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EmailCampaignResponse>> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        var item = await campaigns.GetAsync(organizationId, id, cancellationToken);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Legt eine Kampagne als Entwurf an.</summary>
    [HttpPost]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<EmailCampaignResponse>> Create(EmailCampaignRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var created = await campaigns.CreateAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { id = created.EmailCampaignId }, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Ändert eine Kampagne vor dem Versand.</summary>
    [HttpPatch("{id:guid}")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<EmailCampaignResponse>> Update(Guid id, EmailCampaignRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var updated = await campaigns.UpdateAsync(organizationId, actorId, id, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Löscht eine Kampagne der eigenen Organisation.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await campaigns.DeleteAsync(organizationId, actorId, id, cancellationToken) ? NoContent() : NotFound();
    }

    /// <summary>Liefert Empfängerzahl, übersprungene Empfänger und die gerenderte Vorschau.</summary>
    [HttpPost("{id:guid}/preview")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<EmailCampaignPreviewResponse>> Preview(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        try { return Ok(await campaigns.PreviewAsync(organizationId, id, cancellationToken)); }
        catch (KeyNotFoundException exception) { ModelState.AddModelError("id", exception.Message); return ValidationProblem(ModelState); }
    }

    /// <summary>Plant oder sendet eine bestätigte Kampagne.</summary>
    [HttpPost("{id:guid}/send")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<EmailCampaignResponse>> Send(Guid id, EmailCampaignSendRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return Ok(await campaigns.SendAsync(organizationId, actorId, id, request.Confirmed, cancellationToken)); }
        catch (KeyNotFoundException exception) { ModelState.AddModelError("id", exception.Message); return ValidationProblem(ModelState); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
        catch (SmtpConfigurationException exception) { return Problem(statusCode: 503, title: exception.Message); }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) && organizationId != Guid.Empty;
}

/// <summary>Verwaltet automatisierte Geburtstags- und Jubiläumsnachrichten.</summary>
[ApiController]
[Authorize(Policy = "CommunicationsRead")]
[Route("api/automated-email-rules")]
public sealed class AutomatedEmailRulesController(IAutomatedEmailService rules) : ControllerBase
{
    /// <summary>Listet die Regeln der eigenen Organisation.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AutomatedEmailRuleResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await rules.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Legt eine Regel an.</summary>
    [HttpPost]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<AutomatedEmailRuleResponse>> Create(AutomatedEmailRuleRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return Ok(await rules.CreateAsync(organizationId, actorId, request, cancellationToken)); }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }

    /// <summary>Ändert eine Regel.</summary>
    [HttpPatch("{id:guid}")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<AutomatedEmailRuleResponse>> Update(Guid id, AutomatedEmailRuleRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var updated = await rules.UpdateAsync(organizationId, actorId, id, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception) { ModelState.AddModelError(nameof(request), exception.Message); return ValidationProblem(ModelState); }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) && organizationId != Guid.Empty;
}
