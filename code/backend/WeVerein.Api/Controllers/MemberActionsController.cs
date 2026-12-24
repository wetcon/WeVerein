using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

/// <summary>Führt bestätigte Sammelaktionen für Mitglieder der eigenen Organisation aus.</summary>
[ApiController]
[Authorize(Policy = "MembersWrite")]
[Route("api/members")]
public sealed class MemberActionsController(WeVereinDbContext dbContext) : ControllerBase
{
    /// <summary>Beendet aktive Mitgliedschaften ausschließlich für die explizit bestätigte Auswahl.</summary>
    [HttpPost("bulk-exit")]
    public async Task<ActionResult<BulkMemberExitResponse>> EndMemberships(
        BulkMemberExitRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId) ||
            !Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var administratorId))
        {
            return Forbid();
        }

        var memberIds = request.MemberIds;
        if (memberIds is null || memberIds.Count is < 1 or > 100)
        {
            ModelState.AddModelError(nameof(request.MemberIds), "Select between 1 and 100 members.");
        }
        else if (memberIds.Distinct().Count() != memberIds.Count)
        {
            ModelState.AddModelError(nameof(request.MemberIds), "The selected member IDs must be unique.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        if (memberIds is null)
        {
            return ValidationProblem(ModelState);
        }

        var batchId = Guid.NewGuid();
        dbContext.AuditEntries.Add(CreateAuditEntry(
            organizationId,
            administratorId,
            "BulkMemberExitStarted",
            "MemberBatch",
            batchId,
            $"Requested end date {request.EndDate}; selected {memberIds.Count} members."));
        await dbContext.SaveChangesAsync(cancellationToken);

        var members = await dbContext.Members
            .Include(member => member.Memberships)
            .Where(member => member.OrganizationId == organizationId &&
                             memberIds.Contains(member.MemberId) &&
                             !member.IsDeleted)
            .ToDictionaryAsync(member => member.MemberId, cancellationToken);

        var results = new List<BulkMemberExitItem>(memberIds.Count);
        foreach (var memberId in memberIds)
        {
            if (!members.TryGetValue(memberId, out var member))
            {
                results.Add(new BulkMemberExitItem(memberId, false, "Mitglied nicht gefunden."));
                continue;
            }

            var activeMemberships = member.Memberships
                .Where(membership => string.Equals(membership.Status, "Active", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (activeMemberships.Length == 0)
            {
                results.Add(new BulkMemberExitItem(memberId, false, "Keine aktive Mitgliedschaft vorhanden."));
                continue;
            }

            if (activeMemberships.Any(membership => request.EndDate < membership.StartDate))
            {
                results.Add(new BulkMemberExitItem(memberId, false, "Das Austrittsdatum liegt vor dem Beginn einer Mitgliedschaft."));
                continue;
            }

            foreach (var membership in activeMemberships)
            {
                membership.EndDate = request.EndDate;
                membership.Status = "Ended";
            }

            SynchronizeMemberStatus(member);
            var endedAssignments = await MainGroupService.EndMembershipAsync(
                dbContext, organizationId, member.MemberId, request.EndDate, cancellationToken);
            dbContext.AuditEntries.Add(CreateAuditEntry(
                organizationId,
                administratorId,
                "MembershipEnded",
                "Member",
                member.MemberId,
                $"Ended {activeMemberships.Length} membership(s) on {request.EndDate}; ended {endedAssignments} group assignment(s); batch {batchId}."));
            results.Add(new BulkMemberExitItem(memberId, true, null));
        }

        var successCount = results.Count(item => item.Succeeded);
        dbContext.AuditEntries.Add(CreateAuditEntry(
            organizationId,
            administratorId,
            "BulkMemberExitCompleted",
            "MemberBatch",
            batchId,
            $"Completed {successCount} of {results.Count} selected member exits."));
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new BulkMemberExitResponse(
            batchId,
            results.Count,
            successCount,
            results.Count - successCount,
            results));
    }

    /// <summary>Erstellt einen unveränderlichen Audit-Eintrag für den Sammellauf oder dessen Änderungen.</summary>
    private static AuditEntry CreateAuditEntry(
        Guid organizationId,
        Guid administratorId,
        string action,
        string entityType,
        Guid entityId,
        string changeSummary) =>
        new()
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = changeSummary
        };

    /// <summary>Leitet den Profilstatus aus den vorhandenen Mitgliedschaften ab, ohne deren Historie zu löschen.</summary>
    private static void SynchronizeMemberStatus(Member member)
    {
        if (member.Memberships.Any(membership =>
                string.Equals(membership.Status, "Active", StringComparison.OrdinalIgnoreCase)))
        {
            member.Status = "Active";
            member.ExitDate = null;
            return;
        }

        var latestMembership = member.Memberships
            .OrderByDescending(membership => membership.StartDate)
            .FirstOrDefault();
        if (latestMembership is null)
        {
            return;
        }

        member.Status = string.Equals(latestMembership.Status, "Ended", StringComparison.OrdinalIgnoreCase) ||
                        latestMembership.EndDate is not null
            ? "Former"
            : latestMembership.Status;
        member.ExitDate = member.Status == "Former" ? latestMembership.EndDate : null;
    }
}
