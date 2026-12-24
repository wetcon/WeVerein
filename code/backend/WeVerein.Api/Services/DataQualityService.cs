using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Ermittelt Datenqualitätsbefunde und führt bestätigte Korrekturen aus.</summary>
public sealed class DataQualityService(WeVereinDbContext db)
{
    /// <summary>Ändert eine weiterhin doppelte E-Mail-Adresse nach erneuter Prüfung und protokolliert die Korrektur.</summary>
    public async Task<bool> CorrectDuplicateEmailAsync(
        Guid organizationId, Guid actorId, CorrectDuplicateEmailRequest request, CancellationToken cancellationToken)
    {
        if (!request.Confirmed)
            throw new ArgumentException("Die Korrektur muss ausdrücklich bestätigt werden.");
        var newEmail = request.NewEmail?.Trim();
        if (string.IsNullOrWhiteSpace(newEmail) || newEmail.Length > 320 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(newEmail))
            throw new ArgumentException("Bitte geben Sie eine gültige E-Mail-Adresse ein.");
        if (string.IsNullOrWhiteSpace(request.ExpectedEmail))
            throw new ArgumentException("Die bisherige E-Mail-Adresse ist erforderlich.");

        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var members = await db.Members.Where(item =>
                item.OrganizationId == organizationId && !item.IsDeleted && item.PrimaryEmail != null)
            .ToListAsync(cancellationToken);
        var member = members.SingleOrDefault(item => item.MemberId == request.MemberId);
        if (member is null) return false;
        if (!string.Equals(member.PrimaryEmail!.Trim(), request.ExpectedEmail.Trim(), StringComparison.OrdinalIgnoreCase) ||
            members.Count(item => string.Equals(item.PrimaryEmail!.Trim(), member.PrimaryEmail.Trim(), StringComparison.OrdinalIgnoreCase)) < 2)
            throw new InvalidOperationException("Die Dublette hat sich geändert. Bitte prüfen Sie die Daten erneut.");
        if (members.Any(item => string.Equals(item.PrimaryEmail!.Trim(), newEmail, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Die neue E-Mail-Adresse wird bereits verwendet.");

        member.PrimaryEmail = newEmail;
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            Action = "DataCorrectionConfirmed", EntityType = "Member", EntityId = member.MemberId,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = "Doppelte E-Mail-Adresse korrigiert."
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Ermittelt Dubletten und aktualisiert den Lösungsstatus bestehender Befunde.</summary>
    public async Task<IReadOnlyList<DataQualityFinding>> GetFindingsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var members = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && !item.IsDeleted)
            .ToListAsync(cancellationToken);
        var duplicateIds = members
            .Where(item => !string.IsNullOrWhiteSpace(item.PrimaryEmail))
            .GroupBy(item => item.PrimaryEmail!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.OrderBy(item => item.MemberId).Skip(1))
            .Select(item => item.MemberId)
            .ToHashSet();
        var now = DateTimeOffset.UtcNow;
        var issues = await db.DataQualityIssues.Where(item =>
                item.OrganizationId == organizationId && item.EntityType == "Member" &&
                item.Code == "DuplicateEmail")
            .ToListAsync(cancellationToken);

        foreach (var issue in issues)
        {
            if (!duplicateIds.Contains(issue.EntityId) && !issue.IsResolved)
            {
                issue.IsResolved = true;
                issue.ResolvedAt = now;
            }
        }

        foreach (var memberId in duplicateIds)
        {
            var issue = issues.SingleOrDefault(item =>
                item.EntityId == memberId && item.Code == "DuplicateEmail");
            if (issue is null)
            {
                var member = members.Single(item => item.MemberId == memberId);
                issue = new DataQualityIssue
                {
                    DataQualityIssueId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    EntityType = "Member",
                    EntityId = memberId,
                    Code = "DuplicateEmail",
                    Description = $"Duplicate email address: {member.PrimaryEmail}",
                    DetectedAt = now
                };
                db.DataQualityIssues.Add(issue);
            }
            else
            {
                issue.IsResolved = false;
                issue.ResolvedAt = null;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        var findings = await db.DataQualityIssues.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.DetectedAt)
            .ToListAsync(cancellationToken);
        var membersById = members.ToDictionary(item => item.MemberId);
        return findings.Select(item =>
        {
            membersById.TryGetValue(item.EntityId, out var member);
            var name = member?.MemberType == "Company" ? member.CompanyName :
                string.Join(" ", new[] { member?.FirstName, member?.LastName }.Where(value => !string.IsNullOrWhiteSpace(value)));
            return new DataQualityFinding(item.DataQualityIssueId, item.EntityType, item.EntityId,
                item.Code, item.Description, item.IsResolved, member?.PrimaryEmail, name, member is not null);
        }).ToList();
    }

    public async Task<bool> MergeMembersAsync(
        Guid organizationId,
        Guid actorId,
        MergeMembersRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.Confirmed)
            throw new ArgumentException("A data correction requires explicit confirmation.");
        if (request.SourceMemberId is null || request.TargetMemberId is null ||
            request.SourceMemberId == request.TargetMemberId)
            throw new ArgumentException("SourceMemberId and a different TargetMemberId are required.");

        var source = await db.Members.Include(item => item.Memberships).SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == request.SourceMemberId &&
            !item.IsDeleted, cancellationToken);
        var target = await db.Members.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == request.TargetMemberId &&
            !item.IsDeleted, cancellationToken);
        if (source is null || target is null) return false;
        if (source.PrimaryEmail is null || target.PrimaryEmail is null ||
            !string.Equals(source.PrimaryEmail.Trim(), target.PrimaryEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The selected members no longer have a duplicate email address.");

        foreach (var membership in source.Memberships)
            membership.MemberId = target.MemberId;
        var targetGroupIds = JsonSerializer.Deserialize<Guid[]>(target.GroupIds) ?? [];
        var sourceGroupIds = JsonSerializer.Deserialize<Guid[]>(source.GroupIds) ?? [];
        target.GroupIds = JsonSerializer.Serialize(targetGroupIds.Union(sourceGroupIds).ToArray());
        source.GroupIds = "[]";
        var sourceAssignments = await db.GroupAssignments.Where(item =>
                item.OrganizationId == organizationId && item.MemberId == source.MemberId)
            .ToListAsync(cancellationToken);
        foreach (var assignment in sourceAssignments)
        {
            var targetAssignment = await db.GroupAssignments.SingleOrDefaultAsync(item =>
                    item.OrganizationId == organizationId && item.GroupId == assignment.GroupId &&
                    item.MemberId == target.MemberId, cancellationToken);
            if (targetAssignment is not null)
            {
                if (assignment.ValidFrom is not null || targetAssignment.ValidFrom is not null)
                    throw new InvalidOperationException("Zeitlich begrenzte Gruppenzuordnungen müssen vor der Zusammenführung geprüft werden.");
                db.GroupAssignments.Remove(assignment);
            }
            else
            {
                assignment.MemberId = target.MemberId;
            }
        }

        var contacts = await db.Contacts.Where(item =>
                item.OrganizationId == organizationId && item.MemberId == source.MemberId)
            .ToListAsync(cancellationToken);
        foreach (var contact in contacts) contact.MemberId = target.MemberId;
        var fieldValues = await db.CustomFieldValues.Where(item =>
                item.OrganizationId == organizationId && item.EntityType == "Member" &&
                item.EntityId == source.MemberId)
            .ToListAsync(cancellationToken);
        foreach (var value in fieldValues)
        {
            if (await db.CustomFieldValues.AnyAsync(item =>
                    item.OrganizationId == organizationId && item.CustomFieldId == value.CustomFieldId &&
                    item.EntityType == "Member" && item.EntityId == target.MemberId,
                    cancellationToken))
            {
                db.CustomFieldValues.Remove(value);
            }
            else
            {
                value.EntityId = target.MemberId;
            }
        }

        source.IsDeleted = true;
        db.RecycleBinEntries.Add(new RecycleBinEntry
        {
            RecycleBinEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            EntityType = "Member",
            EntityId = source.MemberId,
            EntityData = JsonSerializer.Serialize(source),
            DeletedBy = actorId,
            DeletedAt = DateTimeOffset.UtcNow
        });
        var issues = await db.DataQualityIssues.Where(item =>
                item.OrganizationId == organizationId && item.EntityType == "Member" &&
                item.Code == "DuplicateEmail" && item.EntityId == source.MemberId && !item.IsResolved)
            .ToListAsync(cancellationToken);
        foreach (var issue in issues)
        {
            issue.IsResolved = true;
            issue.ResolvedAt = DateTimeOffset.UtcNow;
        }

        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "DataCorrectionConfirmed",
            EntityType = "Member",
            EntityId = target.MemberId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = $"Merged member {source.MemberId} into {target.MemberId}."
        });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
