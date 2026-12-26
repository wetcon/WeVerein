using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt Beitragsgruppen und direkte Zahlendenzuordnungen für den eigenen Verein bereit.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/contributions")]
public sealed class ContributionsController(IContributionService service, AdministrationService administration) : ControllerBase
{
    /// <summary>Liefert die Beitragsgruppen des Vereins.</summary>
    [HttpGet("groups")]
    public Task<IActionResult> ListGroups(CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, _) => Ok(await service.ListGroupsAsync(organizationId, cancellationToken)));

    /// <summary>Liefert eine einzelne Beitragsgruppe.</summary>
    [HttpGet("groups/{groupId:guid}")]
    public Task<IActionResult> GetGroup(Guid groupId, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, _) =>
        {
            var group = (await service.ListGroupsAsync(organizationId, cancellationToken)).SingleOrDefault(item => item.ContributionGroupId == groupId);
            return group is null ? NotFound() : Ok(group);
        });

    /// <summary>Legt eine Beitragsgruppe mit Jahresbetrag und Eintrittsregel an.</summary>
    [HttpPost("groups")]
    [Authorize(Policy = "MembersWrite")]
    public Task<IActionResult> CreateGroup(ContributionGroupRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, actorId) =>
        {
            var group = await service.CreateGroupAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(GetGroup), new { groupId = group.ContributionGroupId }, group);
        });

    /// <summary>Ändert eine vorhandene Beitragsgruppe.</summary>
    [HttpPut("groups/{groupId:guid}")]
    [Authorize(Policy = "MembersWrite")]
    public Task<IActionResult> UpdateGroup(Guid groupId, ContributionGroupRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, actorId) =>
        {
            var group = await service.UpdateGroupAsync(organizationId, actorId, groupId, request, cancellationToken);
            return group is null ? NotFound() : Ok(group);
        });

    /// <summary>Löscht eine Beitragsgruppe, wenn sie keinem Mitglied zugeordnet ist.</summary>
    [HttpDelete("groups/{groupId:guid}")]
    [Authorize(Policy = "MembersWrite")]
    public Task<IActionResult> DeleteGroup(Guid groupId, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, actorId) =>
            await service.DeleteGroupAsync(organizationId, actorId, groupId, cancellationToken) ? NoContent() : NotFound());

    /// <summary>Liefert die Beitragszuordnungen eines Mitglieds.</summary>
    [HttpGet("members/{memberId:guid}/assignments")]
    public Task<IActionResult> ListAssignments(Guid memberId, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, _) =>
        {
            var assignments = await service.ListAssignmentsAsync(organizationId, memberId, cancellationToken);
            return assignments is null ? NotFound() : Ok(assignments);
        });

    /// <summary>Ordnet einem Mitglied eine zusätzliche Beitragsgruppe zu.</summary>
    [HttpPost("members/{memberId:guid}/assignments")]
    [Authorize(Policy = "MembersWrite")]
    public Task<IActionResult> Assign(Guid memberId, AssignContributionGroupRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, actorId) =>
        {
            var assignment = await service.AssignAsync(
                organizationId, actorId, memberId, request.ContributionGroupId, request.GroupId, cancellationToken);
            return assignment is null ? NotFound() : CreatedAtAction(nameof(ListAssignments), new { memberId }, assignment);
        });

    /// <summary>Plant einen Beitragsgruppenwechsel zum nächsten Jahresbeginn.</summary>
    [HttpPost("members/{memberId:guid}/changes")]
    [Authorize(Policy = "MembersWrite")]
    public Task<IActionResult> Change(Guid memberId, ChangeContributionGroupRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, actorId) =>
        {
            var assignment = await service.ChangeAsync(
                organizationId, actorId, memberId, request.FromGroupId, request.ToGroupId, request.GroupId, cancellationToken);
            return assignment is null ? NotFound() : CreatedAtAction(nameof(ListAssignments), new { memberId }, assignment);
        });

    /// <summary>Liefert die externen Zahler ohne Bank- und Mandatsdaten.</summary>
    [HttpGet("external-payers")]
    public Task<IActionResult> ListExternalPayers(CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, _) => Ok(await service.ListExternalPayersAsync(organizationId, cancellationToken)));

    /// <summary>Liefert einen externen Zahler ohne Bank- und Mandatsdaten.</summary>
    [HttpGet("external-payers/{payerId:guid}")]
    public Task<IActionResult> GetExternalPayer(Guid payerId, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, _) =>
        {
            var payer = (await service.ListExternalPayersAsync(organizationId, cancellationToken)).SingleOrDefault(item => item.ExternalPayerId == payerId);
            return payer is null ? NotFound() : Ok(payer);
        });

    /// <summary>Legt einen externen Zahler ohne Mitgliedschaft an.</summary>
    [HttpPost("external-payers")]
    [Authorize(Policy = "MembersWrite")]
    public Task<IActionResult> CreateExternalPayer(ExternalPayerRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, actorId) =>
        {
            var payer = await service.CreateExternalPayerAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(GetExternalPayer), new { payerId = payer.ExternalPayerId }, payer);
        });

    /// <summary>Liefert die direkte Zahlendenzuordnung eines Mitglieds.</summary>
    [HttpGet("members/{memberId:guid}/payer")]
    public Task<IActionResult> GetPayer(Guid memberId, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, _) =>
        {
            var payer = await service.GetPayerAsync(organizationId, memberId, cancellationToken);
            return payer is null ? NotFound() : Ok(payer);
        });

    /// <summary>Setzt eine direkte Zahlendenzuordnung oder stellt Selbstzahlung wieder her.</summary>
    [HttpPut("members/{memberId:guid}/payer")]
    [Authorize(Policy = "MembersWrite")]
    public Task<IActionResult> SetPayer(Guid memberId, ContributionPayerRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async (organizationId, actorId) =>
        {
            var payer = await service.SetPayerAsync(organizationId, actorId, memberId, request, cancellationToken);
            return payer is null ? NotFound() : Ok(payer);
        });

    /// <summary>Liefert die Familiengruppen-Auswertung eines Familienbeitrags zum aktuellen Stichtag.</summary>
    [HttpGet("groups/{contributionGroupId:guid}/family-groups")]
    [Authorize(Policy = "AdministrationRead")]
    public async Task<IActionResult> FamilyGroups(Guid contributionGroupId, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        try
        {
            var result = await administration.ListFamilyGroupsAsync(organizationId, contributionGroupId, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(contributionGroupId), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liest die Organisation der angemeldeten Administrationssitzung.</summary>
    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) &&
        organizationId != Guid.Empty;

    /// <summary>Prüft den Organisationskontext und übersetzt erwartete Fachfehler in HTTP-Antworten.</summary>
    private async Task<IActionResult> ExecuteAsync(Func<Guid, Guid, Task<IActionResult>> action)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await action(organizationId, actorId);
        }
        catch (ArgumentException error)
        {
            ModelState.AddModelError("request", error.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = error.Message });
        }
    }
}
