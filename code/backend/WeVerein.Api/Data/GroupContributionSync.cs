using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Data;

/// <summary>Hält die am Mitglied gewählte Beitragsgruppe einer Gruppe mit dem zugehörigen Gruppenzuordnungszeitraum synchron.</summary>
public static class GroupContributionSync
{
    /// <summary>Legt eine fehlende Beitragsgruppe für eine Gruppenzuordnung an oder aktualisiert deren Gültigkeitszeitraum.</summary>
    public static async Task SyncAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid memberId,
        Guid groupId,
        Guid? defaultContributionGroupId,
        DateOnly? validFrom,
        DateOnly? validUntil,
        CancellationToken cancellationToken)
    {
        if (defaultContributionGroupId is null) return;
        var existing = await db.ContributionGroupAssignments
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId &&
                           item.GroupId == groupId &&
                           item.ContributionGroupId == defaultContributionGroupId.Value)
            .OrderByDescending(item => item.ValidFrom)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            if (validFrom is not null) existing.ValidFrom = validFrom.Value;
            existing.ValidUntil = validUntil;
            return;
        }

        var contributionGroup = await db.ContributionGroups.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
                                          item.ContributionGroupId == defaultContributionGroupId.Value,
                cancellationToken);
        if (contributionGroup is null) return;
        var today = await TodayAsync(db, organizationId, cancellationToken);
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            GroupId = groupId,
            ContributionGroupId = contributionGroup.ContributionGroupId,
            ValidFrom = validFrom ?? today,
            ValidUntil = validUntil,
            AnnualAmountAtAssignment = contributionGroup.AnnualAmount,
            EntryRuleAtAssignment = contributionGroup.EntryRule,
            CurrencyAtAssignment = contributionGroup.Currency
        });
    }

    /// <summary>Beendet oder entfernt die mit einer Gruppenzuordnung verknüpften Beitragsgruppen.</summary>
    public static async Task EndForGroupAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid memberId,
        Guid groupId,
        DateOnly endDate,
        bool removeFuture,
        CancellationToken cancellationToken)
    {
        var linked = await db.ContributionGroupAssignments
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId && item.GroupId == groupId)
            .ToListAsync(cancellationToken);
        foreach (var contribution in linked)
        {
            if (removeFuture || contribution.ValidFrom > endDate)
            {
                db.ContributionGroupAssignments.Remove(contribution);
            }
            else if (contribution.ValidUntil is null || contribution.ValidUntil > endDate)
            {
                contribution.ValidUntil = endDate;
            }
        }
    }

    /// <summary>Ermittelt einmalig fehlende Beitragsgruppen für Hauptverein und Abteilungen aus den gespeicherten Importdaten.</summary>
    public static async Task<bool> DeriveGroupContributionsFromImportAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid actorId,
        Guid memberId,
        CancellationToken cancellationToken)
    {
        var hasImport = await db.DfbNetImportSources.AnyAsync(item =>
                            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken) ||
                        await db.DfbNetImportIdentities.AnyAsync(item =>
                            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        if (!hasImport) return false;

        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var groups = await db.Groups
            .Where(item => item.OrganizationId == organizationId && !item.IsDeleted)
            .ToListAsync(cancellationToken);
        var mainGroup = groups.FirstOrDefault(item => item.IsMainGroup);
        if (mainGroup is null) return false;
        var groupAssignments = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId)
            .ToListAsync(cancellationToken);
        if (groupAssignments.Count == 0) return false;
        var contributionGroups = await db.ContributionGroups
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        var contributionsById = contributionGroups.ToDictionary(item => item.ContributionGroupId);
        var memberAssignments = await db.ContributionGroupAssignments
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId)
            .OrderByDescending(item => item.ValidFrom)
            .ToListAsync(cancellationToken);
        var importSources = await db.DfbNetImportSources.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId)
            .OrderByDescending(item => item.ImportedAt)
            .Select(item => item.SourceData)
            .ToListAsync(cancellationToken);
        var today = await TodayAsync(db, organizationId, cancellationToken);
        var changed = false;

        // Auch noch nicht mit einer Gruppe verknüpfte Altzuordnungen können bereits einen Tarif belegen.
        bool HasOverlappingContribution(WeVerein.Api.Domain.Group group, DateOnly validFrom, DateOnly? validUntil,
            ContributionGroupAssignment? assignmentToLink) => memberAssignments.Any(item =>
        {
            if (item == assignmentToLink || item.ValidFrom > validUntil || item.ValidUntil < validFrom)
                return false;
            if (item.GroupId is { } groupId) return groupId == group.GroupId;
            if (item.ContributionGroupId == group.ContributionGroupId) return true;
            return contributionsById.TryGetValue(item.ContributionGroupId, out var tariff) &&
                   (tariff.GroupId == group.GroupId || (group.IsMainGroup && tariff.Scope == "Main"));
        });

        foreach (var sourceData in importSources)
        {
            Dictionary<string, string>? values;
            try
            {
                values = JsonSerializer.Deserialize<Dictionary<string, string>>(sourceData);
            }
            catch (JsonException)
            {
                continue;
            }
            if (values is null) continue;
            foreach (var departmentKey in values.Keys
                         .Where(key => Regex.IsMatch(key, @"^Abteilung_\d+$",
                             RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                         .OrderBy(key => key, StringComparer.OrdinalIgnoreCase))
            {
                var departmentName = values[departmentKey]?.Trim();
                if (string.IsNullOrWhiteSpace(departmentName)) continue;
                var index = Regex.Match(departmentKey, @"\d+").Value;
                var targetGroup = string.Equals(departmentName, mainGroup.Name.Trim(),
                    StringComparison.OrdinalIgnoreCase)
                    ? mainGroup
                    : groups.FirstOrDefault(item =>
                        !item.IsMainGroup &&
                        string.Equals(item.Name.Trim(), departmentName, StringComparison.OrdinalIgnoreCase));
                if (targetGroup is null) continue;
                var groupAssignment = groupAssignments.FirstOrDefault(item =>
                    item.GroupId == targetGroup.GroupId && item.MemberId == memberId);
                if (groupAssignment is null) continue;
                var contributionKeys = values.Keys
                    .Where(key => Regex.IsMatch(key, $@"^Beitragsbezeichnung_{index}_\d+$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                foreach (var contributionKey in contributionKeys)
                {
                    var contributionName = values[contributionKey]?.Trim();
                    if (string.IsNullOrWhiteSpace(contributionName)) continue;
                    var contribution = contributionGroups.FirstOrDefault(item =>
                        string.Equals(item.Name.Trim(), contributionName, StringComparison.OrdinalIgnoreCase));
                    if (contribution is null) continue;
                    var subIndex = Regex.Match(contributionKey, @"_(\d+)$").Groups[1].Value;
                    var validFrom = ParseImportDate(values, $"Beitragsstart_{index}_{subIndex}") ??
                                    ParseImportDate(values, $"Abteilungseintritt_{index}") ??
                                    groupAssignment.ValidFrom ?? today;
                    var validUntil = ParseImportDate(values, $"Beitragsende_{index}_{subIndex}") ??
                                      ParseImportDate(values, $"Abteilungsaustritt_{index}") ??
                                      groupAssignment.ValidUntil;
                    if (validUntil is not null && validUntil < today) continue;
                    if (memberAssignments.Any(item =>
                            item.GroupId == targetGroup.GroupId &&
                            item.ContributionGroupId == contribution.ContributionGroupId))
                        continue;
                    var ungrouped = memberAssignments
                        .Where(item => item.GroupId is null &&
                                       item.ContributionGroupId == contribution.ContributionGroupId)
                        .OrderByDescending(item => item.ValidFrom)
                        .FirstOrDefault();
                    if (HasOverlappingContribution(targetGroup, ungrouped?.ValidFrom ?? validFrom,
                            ungrouped is null ? validUntil : ungrouped.ValidUntil, ungrouped))
                        continue;
                    if (targetGroup.ContributionGroupId is null)
                    {
                        targetGroup.ContributionGroupId = contribution.ContributionGroupId;
                        changed = true;
                    }
                    if (contribution.GroupId is null)
                    {
                        contribution.GroupId = targetGroup.GroupId;
                        changed = true;
                    }
                    if (ungrouped is not null)
                    {
                        ungrouped.GroupId = targetGroup.GroupId;
                    }
                    else
                    {
                        var created = new ContributionGroupAssignment
                        {
                            ContributionGroupAssignmentId = Guid.NewGuid(),
                            OrganizationId = organizationId,
                            MemberId = memberId,
                            GroupId = targetGroup.GroupId,
                            ContributionGroupId = contribution.ContributionGroupId,
                            ValidFrom = validFrom,
                            ValidUntil = validUntil,
                            AnnualAmountAtAssignment = contribution.AnnualAmount,
                            EntryRuleAtAssignment = contribution.EntryRule,
                            CurrencyAtAssignment = contribution.Currency
                        };
                        db.ContributionGroupAssignments.Add(created);
                        memberAssignments.Add(created);
                    }
                    changed = true;
                }
            }
        }

        foreach (var groupAssignment in groupAssignments)
        {
            var group = groups.FirstOrDefault(item => item.GroupId == groupAssignment.GroupId);
            if (group is null) continue;
            var linkedContributionGroupIds = contributionGroups
                .Where(item => item.GroupId == group.GroupId)
                .Select(item => item.ContributionGroupId).ToHashSet();
            if (group.ContributionGroupId is { } defaultContributionGroupId)
                linkedContributionGroupIds.Add(defaultContributionGroupId);
            foreach (var linkedContributionGroupId in linkedContributionGroupIds)
            {
                if (memberAssignments.Any(item =>
                        item.GroupId == group.GroupId &&
                        item.ContributionGroupId == linkedContributionGroupId))
                    continue;
                var ungrouped = memberAssignments
                    .Where(item => item.GroupId is null &&
                                   item.ContributionGroupId == linkedContributionGroupId)
                    .OrderByDescending(item => item.ValidFrom)
                    .FirstOrDefault();
                if (ungrouped is null || HasOverlappingContribution(group, ungrouped.ValidFrom, ungrouped.ValidUntil, ungrouped))
                    continue;
                ungrouped.GroupId = group.GroupId;
                changed = true;
            }
        }

        if (!changed)
        {
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            return false;
        }
        if (actorId != Guid.Empty)
        {
            db.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AdministratorId = actorId,
                Action = "ImportedContributionsDerived",
                EntityType = "Member",
                EntityId = memberId,
                OccurredAt = DateTimeOffset.UtcNow,
                ChangeSummary = "Beitragsgruppen für Gruppen aus importierten Daten ermittelt."
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Liest ein optionales Importdatum im deutschen oder ISO-Format.</summary>
    private static DateOnly? ParseImportDate(IReadOnlyDictionary<string, string> values, string key)
    {
        if (!values.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value)) return null;
        return DateOnly.TryParseExact(value.Trim(), ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : null;
    }

    /// <summary>Entfernt alle mit einer Mitglieds-Gruppenzuordnung verknüpften Beitragsgruppen.</summary>
    public static async Task RemoveForGroupAsync(
        WeVereinDbContext db,
        Guid organizationId,
        Guid memberId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var linked = await db.ContributionGroupAssignments
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId && item.GroupId == groupId)
            .ToListAsync(cancellationToken);
        db.ContributionGroupAssignments.RemoveRange(linked);
    }

    /// <summary>Ermittelt das aktuelle Datum in der Zeitzone der Organisation.</summary>
    private static async Task<DateOnly> TodayAsync(
        WeVereinDbContext db, Guid organizationId, CancellationToken cancellationToken)
    {
        var zone = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone)
            .SingleOrDefaultAsync(cancellationToken) ?? "UTC";
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone));
        return DateOnly.FromDateTime(local.DateTime);
    }
}
