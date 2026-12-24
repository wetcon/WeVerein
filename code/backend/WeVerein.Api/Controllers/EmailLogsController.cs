using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using WeVerein.Api.Contracts;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/email-logs")]
public sealed class EmailLogsController(IEmailLogService emailLogService, IAuthorizationService authorizationService) : ControllerBase
{
    /// <summary>Liefert die Versandprotokolle des angefragten Moduls innerhalb der eigenen Organisation.</summary>
    [HttpGet]
    public async Task<ActionResult<EmailLogListResponse>> GetEmailLogs(
        [FromQuery] EmailLogQuery query,
        CancellationToken cancellationToken)
    {
        if (query.Page < 1 || query.PageSize is < 1 or > 100 ||
            (long)(query.Page - 1) * query.PageSize > int.MaxValue)
        {
            ModelState.AddModelError(nameof(query.Page), "Page must be positive and PageSize must be between 1 and 100.");
        }
        if (query.SentAfter is { } sentAfter && query.SentBefore is { } sentBefore &&
            sentAfter > sentBefore)
            ModelState.AddModelError(nameof(query.SentBefore), "SentBefore must not be earlier than SentAfter.");
        if (query.SortDirection is not ("asc" or "desc"))
            ModelState.AddModelError(nameof(query.SortDirection), "SortDirection must be asc or desc.");
        var module = string.IsNullOrWhiteSpace(query.Module) ? "administration" : query.Module.Trim();
        if (!EmailLogModules.TryGetPermission(module, out _))
            ModelState.AddModelError(nameof(query.Module), "Module is not supported.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }
        if (!await CanReadModuleAsync(module)) return Forbid();

        var response = await emailLogService.GetEmailLogsAsync(organizationId, new EmailLogQuery
        {
            Module = module, Status = query.Status, Recipient = query.Recipient,
            SentAfter = query.SentAfter, SentBefore = query.SentBefore, SortDirection = query.SortDirection,
            Page = query.Page, PageSize = query.PageSize
        }, cancellationToken);
        return Ok(response);
    }

    /// <summary>Erfasst ein administratives oder externes Versandresultat.</summary>
    [HttpPost]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<EmailLogResponse>> CreateEmailLog(
        [FromBody] EmailLogRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }
        if (string.IsNullOrWhiteSpace(request.Recipient) ||
            !new EmailAddressAttribute().IsValid(request.Recipient.Trim()) ||
            request.Recipient.Length > 320)
            ModelState.AddModelError(nameof(request.Recipient), "Recipient must be a valid email address.");
        if (string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Length > 500)
            ModelState.AddModelError(nameof(request.Subject), "Subject is required and cannot exceed 500 characters.");
        if (request.Status is not ("Queued" or "Sent" or "Failed" or "Delivered"))
            ModelState.AddModelError(nameof(request.Status), "Status is not supported.");
        if (string.IsNullOrWhiteSpace(request.Module) || request.Module.Length > 100 ||
            !EmailLogModules.TryGetPermission(request.Module.Trim(), out _))
            ModelState.AddModelError(nameof(request.Module), "Module is not supported.");
        if (request.RelatedEntityType?.Length > 100)
            ModelState.AddModelError(nameof(request.RelatedEntityType), "RelatedEntityType cannot exceed 100 characters.");
        if (request.ErrorMessage?.Length > 1000)
            ModelState.AddModelError(nameof(request.ErrorMessage), "ErrorMessage cannot exceed 1000 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var response = await emailLogService.CreateEmailLogAsync(organizationId, request, cancellationToken);
        return CreatedAtAction(nameof(GetEmailLog), new { id = response.EmailLogId }, response);
    }

    /// <summary>Liefert einen einzelnen Protokolleintrag, sofern die Modul-Leseberechtigung besteht.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EmailLogResponse>> GetEmailLog(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }
        var response = await emailLogService.GetEmailLogAsync(organizationId, id, cancellationToken);
        if (response is null) return NotFound();
        if (!await CanReadModuleAsync(response.Module)) return Forbid();
        return Ok(response);
    }

    private async Task<bool> CanReadModuleAsync(string module) =>
        EmailLogModules.TryGetPermission(module, out var policy) &&
        (await authorizationService.AuthorizeAsync(User, policy)).Succeeded;
}

/// <summary>Ordnet den festen Email-Log-Modulen ihre Leseberechtigung zu.</summary>
public static class EmailLogModules
{
    /// <summary>Liefert die für das Modul erforderliche Policy.</summary>
    public static bool TryGetPermission(string module, out string policy)
    {
        policy = module switch
        {
            "administration" => "AdministrationRead",
            "members" => "MembersRead",
            "communications" => "CommunicationsRead",
            "events" => "MeetingsRead",
            "member-portal" => "MembersRead",
            "integrations" => "AdministrationRead",
            "finance" => "FinanceRead",
            "courses" => "CoursesRead",
            _ => ""
        };
        return policy.Length > 0;
    }
}
