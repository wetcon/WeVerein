using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Data;

/// <summary>
/// Hält die Gruppe „Hauptverein“ und ihre Zuordnungen synchron zur Mitgliedschaft.
/// Die Zuordnung entsteht ausschließlich aus dem Eintrittsdatum und endet mit dem Austritt.
/// </summary>
public static class MainGroupService
{
    /// <summary>Fester Name der Gruppe, die die Vereinsmitgliedschaft selbst abbildet.</summary>
    public const string MainGroupName = "Hauptverein";

    /// <summary>Liefert die bestehende Hauptvereinsgruppe einer Organisation, ohne sie anzulegen.</summary>
    public static Task<Group?> FindAsync(
        WeVereinDbContext db,
        Guid organizationId,
        CancellationToken cancellationToken) =>
        db.Groups.FirstOrDefaultAsync(group =>
            group.OrganizationId == organizationId && group.IsMainGroup && !group.IsDeleted,
            cancellationToken);

    /// <summary>Liefert die Hauptvereinsgruppe einer Organisation und legt sie bei Bedarf an.</summary>
    public static async Task<Group> GetOrCreateAsync(
        WeVereinDbContext db,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var existing = await FindAsync(db, organizationId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var group = new Group
        {
            GroupId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = MainGroupName,
            Description = "Vereinsmitgliedschaft; die Zugehörigkeit folgt dem Eintritts- und Austrittsdatum.",
            IsActive = true,
            IsMainGroup = true,
            IsClubAssociationRelevant = false
        };
        db.Groups.Add(group);
        return group;
    }

    /// <summary>
    /// Gleicht die Zuordnung eines Mitglieds zur Hauptvereinsgruppe mit seinem Eintritts- und Austrittsdatum ab.
    /// Eine offene Zuordnung bleibt bestehen, solange das Mitglied aktiv ist.
    /// </summary>
    public static async Task<GroupAssignment?> SynchronizeAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid memberId,
        DateOnly? entryDate,
        DateOnly? exitDate,
        CancellationToken cancellationToken,
        bool initializeContribution = true)
    {
        var group = await FindAsync(db, organizationId, cancellationToken);
        if (group is null)
        {
            if (entryDate is null)
            {
                return null;
            }

            group = await GetOrCreateAsync(db, organizationId, cancellationToken);
        }

        await EnsureEntryMembershipAsync(db, organizationId, memberId, entryDate, exitDate, cancellationToken);
        var assignment = await db.GroupAssignments.FirstOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == group.GroupId &&
            item.MemberId == memberId,
            cancellationToken);

        if (entryDate is null)
        {
            if (assignment is not null)
            {
                db.GroupAssignments.Remove(assignment);
                await GroupContributionSync.RemoveForGroupAsync(
                    db, organizationId, memberId, group.GroupId, cancellationToken);
            }

            return null;
        }

        var validUntil = exitDate is { } exit && exit < entryDate ? entryDate : exitDate;
        if (assignment is null)
        {
            assignment = new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(),
                OrganizationId = organizationId,
                GroupId = group.GroupId,
                MemberId = memberId,
                ValidFrom = entryDate,
                ValidUntil = validUntil
            };
            db.GroupAssignments.Add(assignment);
            await GroupContributionSync.SyncAsync(
                db, organizationId, memberId, group.GroupId,
                initializeContribution ? group.ContributionGroupId : null,
                entryDate, validUntil, cancellationToken);
            return assignment;
        }

        if (assignment.ValidFrom != entryDate || assignment.ValidUntil != validUntil)
        {
            assignment.ValidFrom = entryDate;
            assignment.ValidUntil = validUntil;
        }
        await GroupContributionSync.SyncAsync(
            db, organizationId, memberId, group.GroupId,
            initializeContribution ? group.ContributionGroupId : null,
            entryDate, validUntil, cancellationToken);
        return assignment;
    }

    /// <summary>
    /// Legt aus einem Eintrittsdatum eine Mitgliedschaft an, falls noch keine Mitgliedschaft besteht.
    /// Bestehende Mitgliedschaftszeiträume bleiben dabei unverändert.
    /// </summary>
    public static async Task<Membership?> EnsureEntryMembershipAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid memberId,
        DateOnly? entryDate,
        DateOnly? exitDate,
        CancellationToken cancellationToken)
    {
        if (entryDate is null)
        {
            return null;
        }

        var local = db.Memberships.Local.Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId).ToList();
        var persisted = await db.Memberships.Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId).ToListAsync(cancellationToken);
        var existing = persisted.Concat(local.Where(item => !persisted.Contains(item))).ToList();
        if (existing.Count > 0)
        {
            return existing.OrderBy(item => item.StartDate)
                .FirstOrDefault(item => item.StartDate == entryDate.Value)
                ?? existing.OrderBy(item => item.StartDate).First();
        }

        var member = db.Members.Local.FirstOrDefault(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId)
            ?? await db.Members.FirstOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        var ended = exitDate is not null ||
                    (member is not null && !string.Equals(member.Status, "Active", StringComparison.OrdinalIgnoreCase));
        var membership = new Membership
        {
            MembershipId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            StartDate = entryDate.Value,
            EndDate = exitDate,
            Status = ended ? "Ended" : "Active",
            GroupIds = "[]",
            FeePlanId = null
        };
        db.Memberships.Add(membership);
        if (member is not null && !member.Memberships.Contains(membership))
        {
            member.Memberships.Add(membership);
        }

        return membership;
    }

    /// <summary>
    /// Beendet mit dem Austrittsdatum die Hauptvereinszuordnung und jede weitere Gruppenzuordnung des Mitglieds.
    /// Liefert die Anzahl der beendeten Zuordnungen für Protokoll und Rückmeldung.
    /// </summary>
    public static async Task<int> EndMembershipAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid memberId,
        DateOnly endDate,
        CancellationToken cancellationToken)
    {
        var assignments = await db.GroupAssignments
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId)
            .ToListAsync(cancellationToken);
        var ended = 0;
        foreach (var assignment in assignments)
        {
            if (assignment.ValidUntil is { } current && current <= endDate)
            {
                continue;
            }

            if (assignment.ValidFrom is { } start && start > endDate)
            {
                db.GroupAssignments.Remove(assignment);
                await GroupContributionSync.EndForGroupAsync(
                    db, organizationId, memberId, assignment.GroupId, endDate, removeFuture: true, cancellationToken);
                ended++;
                continue;
            }

            assignment.ValidUntil = endDate;
            await GroupContributionSync.EndForGroupAsync(
                db, organizationId, memberId, assignment.GroupId, endDate, removeFuture: false, cancellationToken);
            ended++;
        }

        return ended;
    }

    /// <summary>Prüft, ob eine Gruppenzuordnung innerhalb einer gültigen Hauptvereinszugehörigkeit liegt.</summary>
    public static async Task<bool> IsWithinMainMembershipAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid memberId,
        DateOnly? validFrom,
        DateOnly? validUntil,
        CancellationToken cancellationToken)
    {
        var mainGroup = await FindAsync(db, organizationId, cancellationToken);
        if (mainGroup is null)
        {
            return false;
        }

        var assignment = await db.GroupAssignments.AsNoTracking().FirstOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == mainGroup.GroupId &&
            item.MemberId == memberId,
            cancellationToken);
        if (assignment is null)
        {
            return false;
        }

        var start = validFrom ?? assignment.ValidFrom;
        var end = validUntil;
        if (assignment.ValidFrom is { } mainStart && start is { } ownStart && ownStart < mainStart)
        {
            return false;
        }

        return assignment.ValidUntil is not { } mainEnd || end is null || end <= mainEnd;
    }
}
