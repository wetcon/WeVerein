using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace WeVerein.Api.Controllers;

[ApiController]
[Route("api/organization")]
[Authorize(Policy = "AdministrationRead")]
public sealed class OrganizationController(AdministrationService administration) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<OrganizationResponse>> Get(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        var organization = await administration.GetOrganizationAsync(organizationId, cancellationToken);
        return organization is null ? NotFound() : Ok(organization);
    }

    [HttpPatch]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<OrganizationResponse>> Update(
        OrganizationUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (request.Name is not null && (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200))
            ModelState.AddModelError(nameof(request.Name), "Name is required and cannot exceed 200 characters.");
        if (request.Abbreviation?.Length > 40 || request.LegalName?.Length > 250 ||
            request.Address?.Length > 1000 || request.ContactEmail?.Length > 320 ||
            request.Language?.Length > 10)
            ModelState.AddModelError(nameof(request), "One or more organization fields exceed their maximum length.");
        if (!string.IsNullOrWhiteSpace(request.ContactEmail) &&
            !new EmailAddressAttribute().IsValid(request.ContactEmail))
            ModelState.AddModelError(nameof(request.ContactEmail), "ContactEmail is invalid.");
        if (request.TimeZone is not null && !IsTimeZone(request.TimeZone))
            ModelState.AddModelError(nameof(request.TimeZone), "TimeZone must be a supported time-zone identifier.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var organization = await administration.UpdateOrganizationAsync(
                organizationId, actorId, request, cancellationToken);
            return organization is null ? NotFound() : Ok(organization);
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError(
                exception.Message == "The abbreviation is already in use." ? nameof(request.Abbreviation) : nameof(request.Settings),
                exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);

    private static bool IsTimeZone(string value)
    {
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(value);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }
}

/// <summary>Stellt die Verwaltung organisationsgebundener Administrationskonten und Einladungen bereit.</summary>
[ApiController]
[Route("api/administrators")]
[Authorize(Policy = "AdministrationRead")]
public sealed class AdministratorsController(AdministrationService administration) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdministratorResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await administration.ListAdministratorsAsync(organizationId, cancellationToken));
    }

    /// <summary>Erstellt eine Einladung nach Prüfung der zugewiesenen Rollen.</summary>
    [HttpPost("invitations")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<AdministratorInvitationResponse>> Invite(
        AdministratorInvitationRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Email) ||
            !new EmailAddressAttribute().IsValid(request.Email.Trim()) ||
            request.Email.Trim().Length > 320)
            ModelState.AddModelError(nameof(request.Email), "A valid email address of at most 320 characters is required.");
        if (request.FirstName?.Length > 100 || request.LastName?.Length > 100)
            ModelState.AddModelError(nameof(request), "Administrator names cannot exceed 100 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var invitation = await administration.InviteAdministratorAsync(
                organizationId, actorId, request, cancellationToken);
            return Accepted(invitation);
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("invitations")]
    public async Task<ActionResult<IReadOnlyList<AdministratorInvitationListItem>>> ListInvitations(
        CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await administration.ListInvitationsAsync(organizationId, cancellationToken));
    }

    /// <summary>Ändert Kontostatus, Rollenzuordnungen und direkte Rollenverwaltungsrechte.</summary>
    [HttpPatch("{administratorId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<AdministratorResponse>> Update(
        Guid administratorId, AdministratorUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (request.FirstName?.Length > 100 || request.LastName?.Length > 100)
            ModelState.AddModelError(nameof(request), "Administrator names cannot exceed 100 characters.");
        if (request.Status is not null && request.Status is not ("Active" or "Inactive"))
            ModelState.AddModelError(nameof(request.Status), "Status must be Active or Inactive.");
        if (request.FirstName is null && request.LastName is null &&
            request.Status is null && request.RoleIds is null && request.HasDirectRoleManagementPermission is null)
            ModelState.AddModelError(nameof(request), "Provide at least one field to update.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var response = await administration.UpdateAdministratorAsync(
                organizationId, actorId, administratorId, request, cancellationToken);
            return response is null ? NotFound() : Ok(response);
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Löscht ein Administrationskonto nach Berechtigungs- und Aussperrschutzprüfung.</summary>
    [HttpDelete("{administratorId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid administratorId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await administration.DeleteAdministratorAsync(
                organizationId, actorId, administratorId, cancellationToken)
                ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Zieht eine offene Einladung und ihre Rollen nach erneuter Berechtigungsprüfung zurück.</summary>
    [HttpDelete("invitations/{invitationId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RevokeInvitation(Guid invitationId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await administration.RevokeInvitationAsync(organizationId, actorId, invitationId, cancellationToken)
                ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Nimmt eine gültige Einladung atomar an und erstellt das Administrationskonto.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("AdminLogin")]
    [HttpPost("invitations/accept")]
    public async Task<IActionResult> AcceptInvitation(
        AdministratorInvitationAcceptanceRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 200)
            ModelState.AddModelError(nameof(request.Token), "A valid invitation token is required.");
        if (string.IsNullOrWhiteSpace(request.Password))
            ModelState.AddModelError(nameof(request.Password), "Password is required.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var accepted = await administration.AcceptAdministratorInvitationAsync(request, cancellationToken);
            return accepted ? NoContent() : NotFound();
        }
        catch (AdministrationConflictException exception)
        {
            ModelState.AddModelError("invitation", exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}

/// <summary>Stellt Rollen und geschützte Änderungen ihrer Berechtigungen bereit.</summary>
[ApiController]
[Route("api/roles")]
[Authorize(Policy = "AdministrationRead")]
public sealed class RolesController(AdministrationService administration) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RoleResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await administration.ListRolesAsync(organizationId, cancellationToken));
    }

    /// <summary>Legt eine Rolle innerhalb der eigenen Berechtigungen an.</summary>
    [HttpPost]
    [Authorize(Policy = "AdministrationWrite")]
    [Authorize(Policy = "RolesManage")]
    [ProducesResponseType<RoleResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoleResponse>> Create(RoleRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var role = await administration.CreateRoleAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(List), null, role);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Zeigt die geplanten Änderungen und betroffenen Konten und Einladungen.</summary>
    [HttpPost("{roleId:guid}/preview")]
    [Authorize(Policy = "AdministrationWrite")]
    [Authorize(Policy = "RolesManage")]
    [ProducesResponseType<RoleChangePreview>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoleChangePreview>> Preview(
        Guid roleId, RoleRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var preview = await administration.PreviewRoleAsync(organizationId, actorId, roleId, request, cancellationToken);
            return preview is null ? NotFound() : Ok(preview);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Übernimmt eine zuvor bestätigte, weiterhin aktuelle Rollenvorschau.</summary>
    [HttpPatch("{roleId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    [Authorize(Policy = "RolesManage")]
    [ProducesResponseType<RoleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoleResponse>> Update(
        Guid roleId, RoleRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var role = await administration.UpdateRoleAsync(
                organizationId, actorId, roleId, request, cancellationToken);
            return role is null ? NotFound() : Ok(role);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Löscht eine bestätigte, nicht mehr verwendete Rolle.</summary>
    [HttpDelete("{roleId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    [Authorize(Policy = "RolesManage")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid roleId, DeleteRoleRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await administration.DeleteRoleAsync(
                organizationId, actorId, roleId, request.Confirmed, cancellationToken) ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (AdministrationConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}

[ApiController]
[Route("api/groups")]
[Authorize(Policy = "AdministrationRead")]
public sealed class GroupsController(AdministrationService administration) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<GroupResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await administration.ListGroupsAsync(organizationId, cancellationToken));
    }

    [HttpPost]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<GroupResponse>> Create(GroupRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var group = await administration.CreateGroupAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(List), null, group);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    [HttpPatch("{groupId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<GroupResponse>> Update(
        Guid groupId, GroupRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var group = await administration.UpdateGroupAsync(
                organizationId, actorId, groupId, request, cancellationToken);
            return group is null ? NotFound() : Ok(group);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    [HttpPost("{groupId:guid}/members")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<GroupAssignmentResponse>> AssignMember(
        Guid groupId, GroupAssignmentRequest request, CancellationToken cancellationToken)
    {
        if (request.PersonType != "Member")
        {
            ModelState.AddModelError(nameof(request.PersonType), "PersonType must be Member.");
            return ValidationProblem(ModelState);
        }
        return await Assign(groupId, request, cancellationToken);
    }

    [HttpGet("{groupId:guid}/assignments")]
    public async Task<ActionResult<IReadOnlyList<GroupAssignmentResponse>>> ListAssignments(
        Guid groupId, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        var assignments = await administration.ListGroupAssignmentsAsync(
            organizationId, groupId, cancellationToken);
        return assignments is null ? NotFound() : Ok(assignments);
    }

    [HttpPost("{groupId:guid}/administrators")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<GroupAssignmentResponse>> AssignAdministrator(
        Guid groupId, GroupAssignmentRequest request, CancellationToken cancellationToken)
    {
        if (request.PersonType != "Administrator")
        {
            ModelState.AddModelError(nameof(request.PersonType), "PersonType must be Administrator.");
            return ValidationProblem(ModelState);
        }
        return await Assign(groupId, request, cancellationToken);
    }

    /// <summary>Beendet eine Gruppenzuordnung regulär zum angegebenen Datum und erhält ihren Zeitraum.</summary>
    [HttpPatch("{groupId:guid}/assignments/{assignmentId:guid}/end")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<GroupAssignmentResponse>> EndAssignment(
        Guid groupId, Guid assignmentId, GroupAssignmentEndRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var ended = await administration.EndGroupAssignmentAsync(
                organizationId, actorId, groupId, assignmentId, request.ValidUntil, cancellationToken);
            return ended is null ? NotFound() : Ok(ended);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    [HttpDelete("{groupId:guid}/assignments/{assignmentId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<IActionResult> RemoveAssignment(
        Guid groupId, Guid assignmentId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        var removed = await administration.RemoveGroupAssignmentAsync(
            organizationId, actorId, groupId, assignmentId, cancellationToken);
        return removed ? NoContent() : NotFound();
    }

    private async Task<ActionResult<GroupAssignmentResponse>> Assign(
        Guid groupId, GroupAssignmentRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var response = await administration.AssignGroupAsync(
                organizationId, actorId, groupId, request, cancellationToken);
            return Ok(response);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = exception.Message });
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}

[ApiController]
[Route("api/custom-fields")]
[Authorize(Policy = "AdministrationRead")]
public sealed class CustomFieldsController(AdministrationService administration) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CustomFieldResponse>>> List(
        [FromQuery] string? entityType, [FromQuery] bool portalOnly = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        if (entityType is not null && entityType is not ("Member" or "Contact" or "Event"))
        {
            ModelState.AddModelError(nameof(entityType), "EntityType is not supported.");
            return ValidationProblem(ModelState);
        }
        var fields = await administration.ListCustomFieldsAsync(
            organizationId, entityType, portalOnly, cancellationToken);
        return Ok(fields);
    }

    [HttpPost]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<CustomFieldResponse>> Create(
        CustomFieldRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var field = await administration.CreateCustomFieldAsync(
                organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(List), new { entityType = field.EntityType }, field);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    [HttpPatch("{fieldId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<CustomFieldResponse>> Update(
        Guid fieldId, CustomFieldRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var field = await administration.UpdateCustomFieldAsync(
                organizationId, actorId, fieldId, request, cancellationToken);
            return field is null ? NotFound() : Ok(field);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    [HttpDelete("{fieldId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<IActionResult> Delete(Guid fieldId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var deleted = await administration.DeleteCustomFieldAsync(
                organizationId, actorId, fieldId, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}

[ApiController]
[Route("api/dashboard")]
[Authorize]
public sealed class DashboardController(
    AdministrationService administration,
    IAuthorizationService authorizationService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DashboardResponse>> Get(CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId)) return Forbid();
        var response = await administration.GetDashboardAsync(
            organizationId,
            administratorId,
            (await authorizationService.AuthorizeAsync(User, "MembersRead")).Succeeded,
            (await authorizationService.AuthorizeAsync(User, "MeetingsRead")).Succeeded,
            (await authorizationService.AuthorizeAsync(User, "TasksRead")).Succeeded,
            cancellationToken,
            (await authorizationService.AuthorizeAsync(User, "AdministrationRead")).Succeeded,
            (await authorizationService.AuthorizeAsync(User, "AuditRead")).Succeeded,
            (await authorizationService.AuthorizeAsync(User, "ContactsRead")).Succeeded,
            (await authorizationService.AuthorizeAsync(User, "FinanceRead")).Succeeded);
        return Ok(response);
    }

    [HttpGet("preferences")]
    public async Task<ActionResult<IReadOnlyList<string>>> GetPreferences(CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId)) return Forbid();
        return Ok(await administration.GetDashboardWidgetsAsync(organizationId, administratorId, cancellationToken));
    }

    [HttpPut("preferences")]
    public async Task<ActionResult<IReadOnlyList<string>>> SavePreferences(
        DashboardPreferenceRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId)) return Forbid();
        if (request.Widgets is null)
        {
            ModelState.AddModelError(nameof(request.Widgets), "Widgets is required.");
            return ValidationProblem(ModelState);
        }
        try
        {
            return Ok(await administration.SaveDashboardWidgetsAsync(
                organizationId, administratorId, request.Widgets, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request.Widgets), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}

[ApiController]
[Route("api/login-entries")]
[Authorize(Policy = "AuditRead")]
public sealed class LoginEntriesController(AdministrationService administration) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<LoginEntryListResponse>> List(
        [FromQuery] AuditLogQuery query, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        if (!ValidateQuery(query)) return ValidationProblem(ModelState);
        return Ok(await administration.GetLoginEntriesAsync(organizationId, query, cancellationToken));
    }

    /// <summary>Listet Anmeldeversuche im Mitgliederbereich der eigenen Organisation.</summary>
    [HttpGet("members")]
    public async Task<ActionResult<MemberLoginEntryListResponse>> ListMembers(
        [FromQuery] AuditLogQuery query, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        if (!ValidateQuery(query)) return ValidationProblem(ModelState);
        return Ok(await administration.GetMemberLoginEntriesAsync(organizationId, query, cancellationToken));
    }

    /// <summary>Prüft Seite, Zeitraum und Ergebnisfilter beider Anmeldeprotokolle.</summary>
    private bool ValidateQuery(AuditLogQuery query)
    {
        if (!ValidatePage(query.Page, query.PageSize)) return false;
        if (query.From is { } from && query.To is { } to && from > to)
            ModelState.AddModelError(nameof(query.To), "To must not be earlier than From.");
        if (query.Result is not null && query.Result is not ("Succeeded" or "Failed"))
            ModelState.AddModelError(nameof(query.Result), "Result must be Succeeded or Failed.");
        return ModelState.IsValid;
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    private bool ValidatePage(int page, int pageSize)
    {
        if (page < 1 || (long)(page - 1) * pageSize > int.MaxValue)
            ModelState.AddModelError(nameof(page), "Page must be a supported positive integer.");
        if (pageSize is < 1 or > 100)
            ModelState.AddModelError(nameof(pageSize), "PageSize must be between 1 and 100.");
        return ModelState.IsValid;
    }
}

[ApiController]
[Route("api/notification-logs")]
[Authorize(Policy = "NotificationsRead")]
public sealed class NotificationLogsController(AdministrationService administration) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<IActionResult> Record(
        NotificationLogRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        if (request.Channel is not ("Email" or "Push" or "InApp"))
            ModelState.AddModelError(nameof(request.Channel), "Channel must be Email, Push, or InApp.");
        if (request.Status is not ("Queued" or "Sent" or "Failed" or "Delivered"))
            ModelState.AddModelError(nameof(request.Status), "Status is not supported.");
        if (request.RelatedEntityType?.Length > 100)
            ModelState.AddModelError(nameof(request.RelatedEntityType), "RelatedEntityType cannot exceed 100 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            await administration.RecordNotificationAsync(organizationId, request, cancellationToken);
            return Accepted();
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = exception.Message });
        }
    }

    [HttpGet]
    public async Task<ActionResult<NotificationLogListResponse>> List(
        [FromQuery] NotificationLogQuery query, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId) ||
            organizationId == Guid.Empty) return Forbid();
        if (query.Page < 1 || query.PageSize is < 1 or > 100 ||
            (long)(query.Page - 1) * query.PageSize > int.MaxValue)
        {
            ModelState.AddModelError(nameof(query.Page), "Page must be positive and PageSize must be between 1 and 100.");
            return ValidationProblem(ModelState);
        }
        if (query.From is { } from && query.To is { } to && from > to)
            ModelState.AddModelError(nameof(query.To), "To must not be earlier than From.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        return Ok(await administration.GetNotificationLogsAsync(organizationId, query, cancellationToken));
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;
}

/// <summary>Stellt den organisationsgebundenen Papierkorb und geschützte Änderungen bereit.</summary>
[ApiController]
[Route("api/recycle-bin")]
[Authorize(Policy = "AdministrationRead")]
public sealed class RecycleBinController(RecycleBinService recycleBin, IAuthorizationService authorization) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RecycleBinEntryResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await recycleBin.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Löscht Mitglieder endgültig und verschiebt Gruppen in den Papierkorb.</summary>
    [HttpDelete("{entityType}/{entityId:guid}")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<IActionResult> Trash(
        string entityType, Guid entityId, [FromBody] PermanentDeleteRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (!await CanChangeEntityAsync(entityType)) return Forbid();
        try
        {
            if (string.Equals(entityType.Trim(), "Member", StringComparison.Ordinal))
                return await recycleBin.DeleteMemberAsync(organizationId, actorId, entityId, request.Confirmed, cancellationToken)
                    ? NoContent() : NotFound();
            var moved = await recycleBin.TrashAsync(organizationId, actorId, entityType, entityId, request.Confirmed, cancellationToken);
            return moved ? Accepted() : NotFound();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(entityType), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Löscht eine bestätigte Mitgliederauswahl endgültig und liefert Einzelergebnisse.</summary>
    [HttpPost("Member/bulk")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<BulkMemberDeleteResponse>> TrashMembers(
        [FromBody] BulkMemberDeleteRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (!await CanChangeEntityAsync("Member")) return Forbid();
        if (!request.Confirmed)
        {
            ModelState.AddModelError(nameof(request.Confirmed), "Die gemeinsame Löschung muss ausdrücklich bestätigt werden.");
            return ValidationProblem(ModelState);
        }
        try
        {
            return Ok(await recycleBin.TrashMembersAsync(
                organizationId,
                actorId,
                request.MemberIds,
                request.Confirmed,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request.MemberIds), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Stellt einen Papierkorbeintrag nach Berechtigungsprüfung wieder her.</summary>
    [HttpPost("{entityType}/{entityId:guid}/restore")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<RestoreResult>> Restore(
        string entityType, Guid entityId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (!await CanChangeEntityAsync(entityType)) return Forbid();
        try
        {
            var restored = await recycleBin.RestoreAsync(
                organizationId, actorId, entityType, entityId, cancellationToken);
            return restored is null ? NotFound() : Ok(restored);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(entityType), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Löscht einen Papierkorbeintrag nach Berechtigungsprüfung und Bestätigung.</summary>
    [HttpDelete("{entryId:guid}/permanent")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<IActionResult> PermanentlyDelete(
        Guid entryId, [FromBody] PermanentDeleteRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        var entry = (await recycleBin.ListAsync(organizationId, cancellationToken))
            .SingleOrDefault(item => item.RecycleBinEntryId == entryId);
        if (entry is null) return NotFound();
        if (!await CanChangeEntityAsync(entry.EntityType)) return Forbid();
        try
        {
            var deleted = await recycleBin.PermanentlyDeleteAsync(
                organizationId, actorId, entryId, request.Confirmed, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request.Confirmed), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);

    /// <summary>Prüft für Mitgliederdaten zusätzlich die Mitgliedsberechtigungen.</summary>
    private async Task<bool> CanChangeEntityAsync(string entityType) =>
        !string.Equals(entityType.Trim(), "Member", StringComparison.OrdinalIgnoreCase) ||
        (await authorization.AuthorizeAsync(User, "MembersRead")).Succeeded &&
        (await authorization.AuthorizeAsync(User, "MembersWrite")).Succeeded;
}

/// <summary>Stellt organisationsgebundene Datenqualitätsbefunde und Korrekturen bereit.</summary>
[ApiController]
[Route("api/data-quality")]
[Authorize(Policy = "AdministrationRead")]
public sealed class DataQualityController(DataQualityService dataQuality) : ControllerBase
{
    /// <summary>Ermittelt aktuelle Mitgliederdubletten für leseberechtigte Konten.</summary>
    [HttpGet("findings")]
    [Authorize(Policy = "MembersRead")]
    public async Task<ActionResult<IReadOnlyList<DataQualityFinding>>> GetFindings(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId) ||
            organizationId == Guid.Empty) return Forbid();
        return Ok(await dataQuality.GetFindingsAsync(organizationId, cancellationToken));
    }

    /// <summary>Ändert eine geprüfte doppelte Mitglieder-E-Mail nach ausdrücklicher Bestätigung.</summary>
    [HttpPost("correct-duplicate-email")]
    [Authorize(Policy = "AdministrationWrite")]
    [Authorize(Policy = "MembersRead")]
    [Authorize(Policy = "MembersWrite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CorrectDuplicateEmail(
        CorrectDuplicateEmailRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await dataQuality.CorrectDuplicateEmailAsync(organizationId, actorId, request, cancellationToken)
                ? NoContent() : NotFound();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    [HttpPost("merge-members")]
    [Authorize(Policy = "AdministrationWrite")]
    [Authorize(Policy = "MembersRead")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<IActionResult> MergeMembers(
        MergeMembersRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var merged = await dataQuality.MergeMembersAsync(
                organizationId, actorId, request, cancellationToken);
            return merged ? NoContent() : NotFound();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }
}
