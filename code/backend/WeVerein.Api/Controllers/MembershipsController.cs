using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/members/{memberId}/memberships")]
public sealed class MembershipsController(WeVereinDbContext dbContext) : ControllerBase
{
    /// <summary>Liefert die vollständige, organisationsgebundene Mitgliedschaftshistorie eines Mitglieds.</summary>
    [HttpGet]
    public async Task<ActionResult<MembershipListResponse>> GetMemberships(
        [FromRoute] Guid memberId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }

        var member = await dbContext.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.MemberId == memberId && m.OrganizationId == organizationId && !m.IsDeleted, cancellationToken);

        if (member is null)
        {
            return NotFound("Member not found");
        }

        var memberships = await dbContext.Memberships
            .AsNoTracking()
            .Where(m => m.MemberId == memberId && m.OrganizationId == organizationId)
            .OrderByDescending(m => m.StartDate)
            .Select(m => ToResponse(m))
            .ToListAsync(cancellationToken);

        return Ok(new MembershipListResponse(memberships, memberships.Count));
    }

    /// <summary>Erstellt eine validierte Mitgliedschaft und protokolliert ihren Beginn.</summary>
    [HttpPost]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<MembershipResponse>> CreateMembership(
        [FromRoute] Guid memberId,
        [FromBody] MembershipRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId))
        {
            return Forbid();
        }

        var member = await dbContext.Members
            .Include(m => m.Memberships)
            .FirstOrDefaultAsync(m => m.MemberId == memberId && m.OrganizationId == organizationId && !m.IsDeleted, cancellationToken);

        if (member is null)
        {
            return NotFound("Member not found");
        }

        if (!ValidateRequest(request))
        {
            return ValidationProblem(ModelState);
        }

        var membership = new Membership
        {
            MembershipId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            StartDate = request.StartDate!.Value,
            EndDate = request.EndDate,
            Status = request.Status,
            GroupIds = System.Text.Json.JsonSerializer.Serialize(request.GroupIds ?? new List<Guid>()),
            FeePlanId = request.FeePlanId
        };

        dbContext.Memberships.Add(membership);
        SynchronizeMemberStatus(member);
        await MainGroupService.SynchronizeAsync(
            dbContext, organizationId, memberId, membership.StartDate, membership.EndDate, cancellationToken);
        AddAuditEntry(organizationId, administratorId, member.MemberId, "MembershipStarted", membership.StartDate, membership.EndDate);
        await dbContext.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetMembership), new { memberId, id = membership.MembershipId }, ToResponse(membership));
    }

    /// <summary>Ändert eine Mitgliedschaft, erhält frühere Datensätze und protokolliert den Statuswechsel.</summary>
    [HttpPatch("{id}")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<MembershipResponse>> UpdateMembership(
        [FromRoute] Guid memberId,
        [FromRoute] Guid id,
        [FromBody] MembershipRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId))
        {
            return Forbid();
        }

        var member = await dbContext.Members
            .Include(item => item.Memberships)
            .FirstOrDefaultAsync(
                item => item.MemberId == memberId &&
                        item.OrganizationId == organizationId &&
                        !item.IsDeleted,
                cancellationToken);
        var membership = member?.Memberships.SingleOrDefault(item =>
            item.MembershipId == id && item.OrganizationId == organizationId);
        if (membership is null)
        {
            return NotFound("Membership not found");
        }

        if (!ValidateRequest(request, membership.StartDate))
        {
            return ValidationProblem(ModelState);
        }

        var oldStatus = membership.Status;
        var oldEndDate = membership.EndDate;
        membership.StartDate = request.StartDate ?? membership.StartDate;
        membership.EndDate = request.EndDate;
        membership.Status = request.Status.Trim();
        membership.GroupIds = System.Text.Json.JsonSerializer.Serialize(request.GroupIds ?? new List<Guid>());
        membership.FeePlanId = request.FeePlanId;

        SynchronizeMemberStatus(member!);
        if (membership.EndDate is { } endDate)
        {
            var endedAssignments = await MainGroupService.EndMembershipAsync(
                dbContext, organizationId, memberId, endDate, cancellationToken);
            dbContext.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AdministratorId = administratorId,
                Action = "GroupAssignmentsEnded",
                EntityType = "Member",
                EntityId = memberId,
                OccurredAt = DateTimeOffset.UtcNow,
                ChangeSummary = $"Austritt am {endDate} beendete {endedAssignments} Gruppenzuordnung(en)."
            });
        }

        await MainGroupService.SynchronizeAsync(
            dbContext, organizationId, memberId, membership.StartDate, membership.EndDate, cancellationToken);
        if (!string.Equals(oldStatus, membership.Status, StringComparison.Ordinal) || oldEndDate != membership.EndDate)
        {
            AddAuditEntry(
                organizationId,
                administratorId,
                membership.MemberId,
                membership.Status == "Ended" || membership.EndDate is not null ? "MembershipEnded" : "MembershipUpdated",
                membership.StartDate,
                membership.EndDate);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToResponse(membership));
    }

    /// <summary>Liefert eine Mitgliedschaft nur dann, wenn Mitglied und Organisation übereinstimmen.</summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<MembershipResponse>> GetMembership(
        [FromRoute] Guid memberId,
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }

        var membership = await dbContext.Memberships
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.MembershipId == id && m.MemberId == memberId && m.OrganizationId == organizationId, cancellationToken);

        return membership is null ? NotFound() : Ok(ToResponse(membership));
    }

    /// <summary>Überführt eine Mitgliedschaft in den API-Antwortvertrag.</summary>
    private static MembershipResponse ToResponse(Membership membership)
    {
        var groupIds = System.Text.Json.JsonSerializer.Deserialize<List<Guid>>(membership.GroupIds) ?? new();
        return new MembershipResponse(
            membership.MembershipId,
            membership.StartDate,
            membership.EndDate,
            membership.Status,
            groupIds,
            membership.FeePlanId);
    }

    /// <summary>Liest Organisations- und Akteurs-ID aus der authentifizierten Sitzung.</summary>
    private bool TryGetScope(out Guid organizationId, out Guid administratorId)
    {
        var hasOrganization = Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId);
        var hasAdministrator = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out administratorId);
        return hasOrganization && hasAdministrator;
    }

    /// <summary>Prüft Pflichtfelder und Datumsreihenfolge vor jeder Änderung.</summary>
    private bool ValidateRequest(MembershipRequest request, DateOnly? existingStartDate = null)
    {
        var startDate = request.StartDate ?? existingStartDate;
        if (startDate is null)
        {
            ModelState.AddModelError(nameof(request.StartDate), "StartDate is required.");
        }

        if (startDate is { } start && request.EndDate is { } end && end < start)
        {
            ModelState.AddModelError(nameof(request.EndDate), "EndDate cannot be earlier than StartDate.");
        }

        if (string.Equals(request.Status, "Ended", StringComparison.OrdinalIgnoreCase) && request.EndDate is null)
        {
            ModelState.AddModelError(nameof(request.EndDate), "EndDate is required for an ended membership.");
        }

        if (string.IsNullOrWhiteSpace(request.Status) || request.Status.Length > 40)
        {
            ModelState.AddModelError(nameof(request.Status), "Status is required and cannot exceed 40 characters.");
        }

        return ModelState.IsValid;
    }

    /// <summary>Aktualisiert den Profilstatus und Austrittstermin anhand der gespeicherten Historie.</summary>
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

    /// <summary>Protokolliert Mitgliedschaftsänderungen mit Administrator und UTC-Zeitpunkt.</summary>
    private void AddAuditEntry(
        Guid organizationId,
        Guid administratorId,
        Guid memberId,
        string action,
        DateOnly startDate,
        DateOnly? endDate)
    {
        dbContext.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            Action = action,
            EntityType = "Member",
            EntityId = memberId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = $"Membership period: {startDate} to {endDate?.ToString() ?? "open"}."
        });
    }
}

public sealed record MembershipListResponse(
    IReadOnlyList<MembershipResponse> Items,
    int TotalCount);
