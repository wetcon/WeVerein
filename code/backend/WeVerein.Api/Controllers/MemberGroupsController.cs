using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt die Gruppen- und Abteilungsübersicht mit Mitgliederlisten und Mitgliedszuordnungen im Hauptbereich bereit.</summary>
[ApiController]
[Route("api/member-groups")]
[Authorize(Policy = "MembersRead")]
public sealed class MemberGroupsController(
    AdministrationService administration,
    IContributionService contributions) : ControllerBase
{
    /// <summary>Liefert alle Gruppen des Vereins mit der Anzahl aktuell gültiger Mitgliedszuordnungen.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MemberGroupSummaryResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await administration.ListMemberGroupSummariesAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert die Mitgliederliste einer Gruppe mit Gültigkeitszeiträumen.</summary>
    [HttpGet("{groupId:guid}/members")]
    public async Task<ActionResult<IReadOnlyList<GroupMemberResponse>>> Members(
        Guid groupId, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        var members = await administration.ListGroupMembersAsync(organizationId, groupId, cancellationToken);
        return members is null ? NotFound() : Ok(members);
    }

    /// <summary>Ordnet ein Mitglied mit Gültigkeitsdatum einer Gruppe zu.</summary>
    [HttpPost("{groupId:guid}/members")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<GroupAssignmentResponse>> AssignMember(
        Guid groupId, GroupMemberAssignmentRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var response = await administration.AssignGroupAsync(
                organizationId, actorId, groupId,
                new GroupAssignmentRequest("Member", request.MemberId, request.ValidFrom, request.ValidUntil,
                    request.ContributionGroupId),
                cancellationToken);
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

    /// <summary>Entfernt eine Mitgliedszuordnung aus einer Gruppe.</summary>
    [HttpDelete("{groupId:guid}/members/{assignmentId:guid}")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<IActionResult> RemoveMember(
        Guid groupId, Guid assignmentId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var removed = await administration.RemoveMemberGroupAssignmentAsync(
                organizationId, actorId, groupId, assignmentId, cancellationToken);
            return removed ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Ändert die Beitragsgruppe eines Mitglieds für eine Gruppe oder den Hauptverein.</summary>
    [HttpPut("{groupId:guid}/members/{memberId:guid}/contribution")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<GroupContributionResponse>> SetContribution(
        Guid groupId,
        Guid memberId,
        GroupContributionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            var response = await contributions.SetGroupContributionAsync(
                organizationId, actorId, memberId, groupId, request.ContributionGroupId, cancellationToken);
            return response is null ? NotFound() : Ok(response);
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

    /// <summary>Liest die Organisation der angemeldeten Administrationssitzung.</summary>
    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    /// <summary>Liest Organisation und handelndes Administrationskonto aus der Sitzung.</summary>
    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}
