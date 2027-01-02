using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet organisationsgebundene Papierkorbeinträge und deren Wiederherstellung.</summary>
public sealed class RecycleBinService(WeVereinDbContext db)
{
    public async Task<IReadOnlyList<RecycleBinEntryResponse>> ListAsync(
        Guid organizationId, CancellationToken cancellationToken) =>
        await db.RecycleBinEntries.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && !item.IsPermanentlyDeleted)
            .OrderByDescending(item => item.DeletedAt)
            .Select(item => new RecycleBinEntryResponse(
                item.RecycleBinEntryId, item.EntityType, item.EntityId, item.DeletedAt, item.DeletedBy))
            .ToListAsync(cancellationToken);

    /// <summary>Verschiebt einen Datensatz unter Prüfung seiner aktiven Beziehungen in den Papierkorb.</summary>
    public async Task<bool> TrashAsync(
        Guid organizationId,
        Guid actorId,
        string entityType,
        Guid entityId,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        var type = NormalizeEntityType(entityType);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var existing = await db.RecycleBinEntries.AnyAsync(item =>
            item.OrganizationId == organizationId && item.EntityType == type &&
            item.EntityId == entityId && !item.IsPermanentlyDeleted,
            cancellationToken);
        if (existing)
        {
            return false;
        }

        string serialized;
        switch (type)
        {
            case "Member":
            {
                var member = await db.Members.SingleOrDefaultAsync(item =>
                    item.OrganizationId == organizationId && item.MemberId == entityId && !item.IsDeleted,
                    cancellationToken);
                if (member is null) return false;
                if (!confirmed) throw new ArgumentException("Das Verschieben des Mitglieds in den Papierkorb muss bestätigt werden.");
                if (member.PaysForOthers || await db.ContributionPayerAssignments.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.PayerMemberId == entityId,
                        cancellationToken))
                    throw new InvalidOperationException("Das Mitglied ist als Zahler für andere Mitglieder zugeordnet und kann nicht gelöscht werden.");
                serialized = JsonSerializer.Serialize(member);
                member.IsDeleted = true;
                var account = await db.MemberAccounts.SingleOrDefaultAsync(item =>
                    item.OrganizationId == organizationId && item.MemberId == entityId, cancellationToken);
                if (account is not null) account.SecurityStamp = Guid.NewGuid();
                break;
            }
            case "Group":
            {
                var group = await db.Groups.SingleOrDefaultAsync(item =>
                    item.OrganizationId == organizationId && item.GroupId == entityId && !item.IsDeleted,
                    cancellationToken);
                if (group is null) return false;
                if (group.IsMainGroup)
                    throw new InvalidOperationException("Die Gruppe Hauptverein bildet die Vereinsmitgliedschaft ab und kann nicht gelöscht werden.");
                if (group.ContributionGroupId is not null ||
                    await db.ContributionGroups.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entityId, cancellationToken) ||
                    await db.ContributionGroupAssignments.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entityId, cancellationToken) ||
                    await db.ContributionClaims.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entityId, cancellationToken) ||
                    await db.ContributionRuns.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entityId, cancellationToken))
                    throw new InvalidOperationException("Die Gruppe hat zugewiesene Beiträge und kann nicht gelöscht werden.");
                var assignments = await db.GroupAssignments.Where(item =>
                        item.OrganizationId == organizationId && item.GroupId == entityId)
                    .ToListAsync(cancellationToken);
                if (assignments.Count > 0 && !confirmed)
                    throw new InvalidOperationException("The group has assignments. Confirm moving the group and its assignments to the recycle bin.");
                serialized = JsonSerializer.Serialize(new GroupSnapshot(group, assignments.ToArray()));
                foreach (var memberId in assignments.Where(item => item.MemberId != null)
                             .Select(item => item.MemberId!.Value).Distinct())
                {
                    var member = await db.Members.SingleOrDefaultAsync(item =>
                        item.OrganizationId == organizationId && item.MemberId == memberId,
                        cancellationToken);
                    if (member is null) continue;
                    var groupIds = JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? [];
                    member.GroupIds = JsonSerializer.Serialize(groupIds.Where(id => id != entityId).ToArray());
                }
                db.GroupAssignments.RemoveRange(assignments);
                db.ContributionGroupAssignments.RemoveRange(await db.ContributionGroupAssignments
                    .Where(item => item.OrganizationId == organizationId && item.GroupId == entityId)
                    .ToListAsync(cancellationToken));
                group.IsDeleted = true;
                break;
            }
            default:
                throw new ArgumentException("Only Member and Group records can currently be moved to the recycle bin.");
        }

        db.RecycleBinEntries.Add(new RecycleBinEntry
        {
            RecycleBinEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            EntityType = type,
            EntityId = entityId,
            EntityData = serialized,
            DeletedBy = actorId,
            DeletedAt = DateTimeOffset.UtcNow
        });
        AddAudit(organizationId, actorId, type, entityId, "EntityDeleted");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Löscht ein bestätigtes aktives Mitglied mit seinen eigenen Daten und löst fremde Verknüpfungen.</summary>
    public async Task<bool> DeleteMemberAsync(
        Guid organizationId, Guid actorId, Guid memberId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Die endgültige Löschung des Mitglieds muss bestätigt werden.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var member = await db.Members.Include(item => item.Memberships).SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted, cancellationToken);
        if (member is null) return false;
        await RemoveMemberAsync(organizationId, actorId, member, cancellationToken);
        AddAudit(organizationId, actorId, "Member", memberId, "EntityPermanentlyDeleted");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Entfernt Mitgliedsdaten und löst die Verknüpfungen anderer Datensätze innerhalb der Löschtransaktion.</summary>
    private async Task RemoveMemberAsync(Guid organizationId, Guid actorId, Member member, CancellationToken cancellationToken)
    {
        var memberId = member.MemberId;
        if (member.PaysForOthers || await db.ContributionPayerAssignments.AnyAsync(item =>
                item.OrganizationId == organizationId && item.PayerMemberId == memberId, cancellationToken))
            throw new InvalidOperationException("Das Mitglied ist als Zahler für andere Mitglieder zugeordnet und kann nicht gelöscht werden.");
        var contacts = await db.Contacts.Where(item => item.OrganizationId == organizationId && item.MemberId == memberId)
            .ToListAsync(cancellationToken);
        foreach (var contact in contacts) contact.MemberId = null;
        var payers = await db.ContributionPayerAssignments.Where(item =>
            item.OrganizationId == organizationId && (item.MemberId == memberId || item.PayerMemberId == memberId))
            .ToListAsync(cancellationToken);
        db.ContributionPayerAssignments.RemoveRange(payers);
        var accounts = await db.MemberBankAccounts.Where(item => item.OrganizationId == organizationId && item.PayerMemberId == memberId)
            .ToListAsync(cancellationToken);
        var accountIds = accounts.Select(item => item.MemberBankAccountId).ToArray();
        var mandates = await db.DirectDebitMandates.Where(item => item.OrganizationId == organizationId &&
            (item.PayerMemberId == memberId || (item.MemberBankAccountId != null && accountIds.Contains(item.MemberBankAccountId.Value))))
            .ToListAsync(cancellationToken);
        foreach (var mandate in mandates)
        {
            if (mandate.PayerMemberId == memberId) db.DirectDebitMandates.Remove(mandate);
            else { mandate.MemberBankAccountId = null; mandate.RequiresReview = true; }
        }
        db.MemberBankAccounts.RemoveRange(accounts);
        db.MemberAccounts.RemoveRange(await db.MemberAccounts.Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId).ToListAsync(cancellationToken));
        db.GroupAssignments.RemoveRange(await db.GroupAssignments.Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId).ToListAsync(cancellationToken));
        db.CustomFieldValues.RemoveRange(await db.CustomFieldValues.Where(item =>
            item.OrganizationId == organizationId && item.EntityType == "Member" && item.EntityId == memberId).ToListAsync(cancellationToken));
        db.MemberHonors.RemoveRange(await db.MemberHonors.Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId).ToListAsync(cancellationToken));
        db.DataQualityIssues.RemoveRange(await db.DataQualityIssues.Where(item =>
            item.OrganizationId == organizationId && item.EntityType == "Member" && item.EntityId == memberId).ToListAsync(cancellationToken));
        var requests = await db.MemberRequests.Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId).ToListAsync(cancellationToken);
        if (requests.Count > 0)
        {
            var requestIds = requests.Select(item => item.MemberRequestId).ToArray();
            var attachments = await db.MemberRequestAttachments.Where(item =>
                item.OrganizationId == organizationId && item.MemberRequestId != null &&
                requestIds.Contains(item.MemberRequestId.Value)).ToListAsync(cancellationToken);
            if (attachments.Count > 0)
            {
                var today = await OrganizationClock.GetLocalTodayAsync(db, organizationId, cancellationToken);
                var fallbackRetainUntil = new DateOnly(today.Year + 10, 12, 31);
                foreach (var attachment in attachments)
                {
                    attachment.RetainUntil ??= fallbackRetainUntil;
                    attachment.MemberRequestId = null;
                    AddAudit(organizationId, actorId, "MemberRequestAttachment",
                        attachment.MemberRequestAttachmentId, "MemberRequestAttachmentRetained",
                        "Beleg bei Mitgliedslöschung bis zum Fristende aufbewahrt.");
                }
            }
            db.MemberRequests.RemoveRange(requests);
        }
        db.Members.Remove(member);
    }

    /// <summary>Löscht bestätigte Mitglieder einzeln endgültig und protokolliert Teilergebnisse.</summary>
    public async Task<BulkMemberDeleteResponse> TrashMembersAsync(
        Guid organizationId,
        Guid actorId,
        IReadOnlyList<Guid> memberIds,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        if (!confirmed)
            throw new ArgumentException("Die gemeinsame Löschung muss ausdrücklich bestätigt werden.", nameof(confirmed));
        if (memberIds is null || memberIds.Count == 0 || memberIds.Count > 100)
            throw new ArgumentException("Wählen Sie zwischen 1 und 100 Mitgliedern aus.", nameof(memberIds));
        if (memberIds.Distinct().Count() != memberIds.Count)
            throw new ArgumentException("Die Auswahl enthält doppelte Mitglieds-IDs.", nameof(memberIds));

        var batchId = Guid.NewGuid();
        AddAudit(
            organizationId,
            actorId,
            "RecycleBin",
            batchId,
            "BulkMemberDeleteStarted",
            $"BatchId={batchId}; RequestedCount={memberIds.Count}");
        await db.SaveChangesAsync(cancellationToken);

        var items = new List<BulkMemberDeleteItem>(memberIds.Count);
        foreach (var memberId in memberIds)
        {
            try
            {
                var succeeded = await DeleteMemberAsync(
                    organizationId,
                    actorId,
                    memberId,
                    confirmed: true,
                    cancellationToken);
                items.Add(new BulkMemberDeleteItem(
                    memberId,
                    succeeded,
                    succeeded ? null : "Mitglied ist nicht verfügbar."));
            }
            catch (InvalidOperationException exception)
            {
                items.Add(new BulkMemberDeleteItem(memberId, false, exception.Message));
            }
        }

        var successCount = items.Count(item => item.Succeeded);
        AddAudit(
            organizationId,
            actorId,
            "RecycleBin",
            batchId,
            "BulkMemberDeleteCompleted",
            $"BatchId={batchId}; RequestedCount={memberIds.Count}; SucceededCount={successCount}");
        await db.SaveChangesAsync(cancellationToken);
        return new BulkMemberDeleteResponse(
            batchId,
            memberIds.Count,
            successCount,
            memberIds.Count - successCount,
            items);
    }

    /// <summary>Stellt einen Datensatz und weiterhin gültige Zuordnungen wieder her.</summary>
    public async Task<RestoreResult?> RestoreAsync(
        Guid organizationId,
        Guid actorId,
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken)
    {
        var type = NormalizeEntityType(entityType);
        var entry = await db.RecycleBinEntries.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.EntityType == type &&
            item.EntityId == entityId && !item.IsPermanentlyDeleted,
            cancellationToken);
        if (entry is null) return null;
        var warnings = new List<string>();

        switch (type)
        {
            case "Member":
            {
                var member = await db.Members.SingleOrDefaultAsync(item =>
                    item.OrganizationId == organizationId && item.MemberId == entityId,
                    cancellationToken);
                if (member is null)
                    throw new InvalidOperationException("The deleted member record no longer exists.");
                var conflict = await db.Members.AnyAsync(item =>
                    item.OrganizationId == organizationId && !item.IsDeleted &&
                    item.MemberId != entityId && member.PrimaryEmail != null &&
                    item.PrimaryEmail != null &&
                    item.PrimaryEmail.ToLower() == member.PrimaryEmail.ToLower(),
                    cancellationToken);
                if (conflict)
                    throw new InvalidOperationException("A member with the same email now exists.");
                member.IsDeleted = false;
                await MainGroupService.SynchronizeAsync(
                    db, organizationId, member.MemberId, member.EntryDate, member.ExitDate, cancellationToken);
                break;
            }
            case "Group":
            {
                var snapshot = JsonSerializer.Deserialize<GroupSnapshot>(entry.EntityData)
                    ?? throw new InvalidOperationException("The stored group snapshot is invalid.");
                var group = await db.Groups.SingleOrDefaultAsync(item =>
                    item.OrganizationId == organizationId && item.GroupId == entityId,
                    cancellationToken);
                if (group is null)
                    throw new InvalidOperationException("The deleted group record no longer exists.");
                var nameConflict = await db.Groups.AnyAsync(item =>
                    item.OrganizationId == organizationId && item.GroupId != entityId &&
                    !item.IsDeleted && item.Name.ToLower() == snapshot.Group.Name.ToLower(),
                    cancellationToken);
                if (nameConflict)
                    throw new InvalidOperationException("A group with the same name now exists.");
                var parentGroupId = snapshot.Group.ParentGroupId;
                if (parentGroupId is { } parentId &&
                    !await db.Groups.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == parentId &&
                        item.IsActive && !item.IsDeleted,
                        cancellationToken))
                {
                    parentGroupId = null;
                    warnings.Add("Die übergeordnete Gruppe ist nicht mehr verfügbar und wurde nicht zugeordnet.");
                }

                group.IsDeleted = false;
                group.Name = snapshot.Group.Name;
                group.Description = snapshot.Group.Description;
                group.ParentGroupId = parentGroupId;
                group.IsActive = snapshot.Group.IsActive;
                foreach (var oldAssignment in snapshot.Assignments)
                {
                    var personExists = oldAssignment.MemberId is { } memberId
                        ? await db.Members.AnyAsync(item =>
                            item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted,
                            cancellationToken)
                        : await db.Users.AnyAsync(item =>
                            item.OrganizationId == organizationId &&
                            item.Id == oldAssignment.AdministratorId && item.Status == "Active",
                            cancellationToken);
                    if (!personExists)
                    {
                        warnings.Add("Eine Person ist nicht mehr verfügbar und wurde nicht zugeordnet.");
                        continue;
                    }
                    db.GroupAssignments.Add(new GroupAssignment
                    {
                        GroupAssignmentId = Guid.NewGuid(),
                        OrganizationId = organizationId,
                        GroupId = entityId,
                        MemberId = oldAssignment.MemberId,
                        AdministratorId = oldAssignment.AdministratorId,
                        ValidFrom = oldAssignment.ValidFrom,
                        ValidUntil = oldAssignment.ValidUntil
                    });
                    if (oldAssignment.MemberId is { } assignedMemberId && oldAssignment.ValidFrom is null)
                    {
                        var member = await db.Members.SingleAsync(item =>
                            item.OrganizationId == organizationId && item.MemberId == assignedMemberId,
                            cancellationToken);
                        var groupIds = JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? [];
                        if (!groupIds.Contains(entityId))
                            member.GroupIds = JsonSerializer.Serialize(groupIds.Append(entityId).ToArray());
                    }
                }

                break;
            }
            default:
                throw new ArgumentException("This entity type cannot be restored.");
        }

        db.RecycleBinEntries.Remove(entry);
        AddAudit(organizationId, actorId, type, entityId, "EntityRestored");
        await db.SaveChangesAsync(cancellationToken);
        return new RestoreResult(entityId, type, warnings);
    }

    /// <summary>Löscht einen bestätigten Papierkorbeintrag und seine abhängigen Zuordnungen endgültig.</summary>
    public async Task<bool> PermanentlyDeleteAsync(
        Guid organizationId,
        Guid actorId,
        Guid entryId,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        if (!confirmed)
            throw new ArgumentException("Permanent deletion requires explicit confirmation.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var entry = await db.RecycleBinEntries.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.RecycleBinEntryId == entryId &&
            !item.IsPermanentlyDeleted,
            cancellationToken);
        if (entry is null) return false;

        if (entry.EntityType == "Group")
        {
            if (await db.Groups.AnyAsync(item =>
                    item.OrganizationId == organizationId && item.ParentGroupId == entry.EntityId,
                    cancellationToken))
                throw new InvalidOperationException("Die Gruppe wird noch als übergeordnete Gruppe verwendet.");
            var group = await db.Groups.SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.GroupId == entry.EntityId,
                cancellationToken);
            if (group is not null)
            {
                if (group.IsMainGroup)
                    throw new InvalidOperationException("Die Gruppe Hauptverein kann nicht endgültig gelöscht werden.");
                if (group.ContributionGroupId is not null ||
                    await db.ContributionGroups.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entry.EntityId, cancellationToken) ||
                    await db.ContributionGroupAssignments.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entry.EntityId, cancellationToken) ||
                    await db.ContributionClaims.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entry.EntityId, cancellationToken) ||
                    await db.ContributionRuns.AnyAsync(item =>
                        item.OrganizationId == organizationId && item.GroupId == entry.EntityId, cancellationToken))
                    throw new InvalidOperationException("Die Gruppe hat zugewiesene Beiträge und kann nicht gelöscht werden.");
                db.Groups.Remove(group);
            }
        }
        else if (entry.EntityType == "Member")
        {
            var member = await db.Members.Include(item => item.Memberships).SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == entry.EntityId,
                cancellationToken);
            if (member is not null) await RemoveMemberAsync(organizationId, actorId, member, cancellationToken);
        }

        AddAudit(organizationId, actorId, entry.EntityType, entry.EntityId, "EntityPermanentlyDeleted");
        db.RecycleBinEntries.Remove(entry);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static string NormalizeEntityType(string entityType) =>
        entityType.Trim() switch
        {
            "Member" => "Member",
            "Group" => "Group",
            _ => throw new ArgumentException("EntityType must be Member or Group.")
        };

    private void AddAudit(
        Guid organizationId,
        Guid actorId,
        string entityType,
        Guid entityId,
        string action,
        string? changeSummary = null) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = changeSummary ?? action
        });

    private sealed record GroupSnapshot(Group Group, GroupAssignment[] Assignments);
}
