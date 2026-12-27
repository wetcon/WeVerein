using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;

namespace WeVerein.Api.Services;

/// <summary>Ermittelt organisationsgebundene Zeitreihen, Verteilungen und Protokollvorschauen.</summary>
public sealed partial class AdministrationService
{
    /// <summary>Lädt die offenen Anträge mit einem erreichbaren Mitgliedsprofil derselben Organisation.</summary>
    private Task<DashboardMemberRequestItem[]> LoadOpenMemberRequestsAsync(Guid organizationId, CancellationToken ct) =>
        (from request in db.MemberRequests.AsNoTracking()
         join member in db.Members.AsNoTracking() on new { request.OrganizationId, request.MemberId }
             equals new { member.OrganizationId, member.MemberId }
         where request.OrganizationId == organizationId && request.Status == "Open" && !member.IsDeleted
         orderby request.SubmittedAt descending, request.MemberRequestId
         select new DashboardMemberRequestItem(request.MemberRequestId, member.MemberId,
             MemberPortalAccess.DisplayName(member.FirstName, member.LastName, member.CompanyName),
             request.RequestType, request.SubmittedAt)).ToArrayAsync(ct);

    /// <summary>Verwendet Vereinsdaten je Mitglied; parallele Abteilungsmitgliedschaften sind keine neuen Eintritte.</summary>
    private async Task LoadMemberMetricsAsync(DashboardResponse result, Guid organizationId, DateOnly today, CancellationToken ct)
    {
        var members = await db.Members.AsNoTracking()
            .Where(m => m.OrganizationId == organizationId && !m.IsDeleted)
            .Select(m => new
            {
                m.Status, m.EntryDate, m.ExitDate,
                Periods = m.Memberships.Where(p => p.OrganizationId == organizationId)
                    .Select(p => new { p.StartDate, p.EndDate }).ToList()
            }).ToListAsync(ct);
        var start = new DateOnly(today.Year, today.Month, 1);
        var totals = new int?[11];
        Array.Fill(totals, 0);
        var entries = 0;
        var exits = 0;
        foreach (var member in members)
        {
            var periods = member.Periods.OrderBy(p => p.StartDate).ToArray();
            var first = member.EntryDate ?? periods.FirstOrDefault()?.StartDate;
            var last = member.ExitDate;
            if (last == null && member.Status is "Former" or "Inactive" && periods.Length > 0 && periods.All(p => p.EndDate.HasValue))
                last = periods.Max(p => p.EndDate);
            if (first >= start && first <= today) entries++;
            if (last >= start && last <= today) exits++;
            for (var i = 0; i < totals.Length; i++)
            {
                var day = start.AddMonths(i - 10).AddDays(-1);
                if (last <= day || first > day) continue;
                if (first == null || (last == null && member.Status is "Former" or "Inactive"))
                    totals[i] = null;
                else if (periods.Length == 0 || day < periods[0].StartDate ||
                         periods.Any(p => p.StartDate <= day && (p.EndDate == null || p.EndDate > day)) ||
                         (member.Status == "Active" && day >= periods[^1].StartDate))
                    totals[i]++;
            }
        }
        result.Entries = entries;
        result.Exits = exits;
        result.ActiveMembers = members.Count(m => m.Status == "Active");
        result.FormerMembers = members.Count(m => m.Status is "Former" or "Inactive");
        result.History = [.. totals.Select((count, i) =>
            new DashboardValue(start.AddMonths(i - 11).ToString("MM/yyyy"), count)),
            new DashboardValue(today.ToString("MM/yyyy"), result.ActiveMembers)];
    }

    /// <summary>Zählt gültige Zuordnungen pro aktiver Gruppe auch bei gleichnamigen Gruppen getrennt.</summary>
    private async Task<DashboardValue[]> CountAssignmentsAsync(Guid organizationId, DateOnly day, bool contributions, CancellationToken ct)
    {
        var active = db.Members.Where(m => m.OrganizationId == organizationId && !m.IsDeleted && m.Status == "Active")
            .Select(m => m.MemberId);
        var groups = contributions
            ? db.ContributionGroups.Where(g => g.OrganizationId == organizationId && g.IsActive)
                .Select(g => new { Id = g.ContributionGroupId, g.Name })
            : db.Groups.Where(g => g.OrganizationId == organizationId && g.IsActive && !g.IsDeleted)
                .Select(g => new { Id = g.GroupId, g.Name });
        var pairs = contributions
            ? db.ContributionGroupAssignments.Where(a => a.OrganizationId == organizationId &&
                a.ValidFrom <= day && (a.ValidUntil == null || a.ValidUntil >= day) && active.Contains(a.MemberId))
                .Select(a => new { Id = a.ContributionGroupId, a.MemberId })
            : db.GroupAssignments.Where(a => a.OrganizationId == organizationId && a.MemberId != null &&
                (a.ValidFrom == null || a.ValidFrom <= day) && (a.ValidUntil == null || a.ValidUntil >= day) &&
                active.Contains(a.MemberId.Value)).Select(a => new { Id = a.GroupId, MemberId = a.MemberId!.Value });
        var counts = await pairs.Distinct().GroupBy(a => a.Id)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        // Der Hauptverein steht als Bezugsgröße immer an erster Stelle der Auswertung.
        return (await groups.OrderByDescending(g => g.Name == MainGroupService.MainGroupName).ThenBy(g => g.Name).ToListAsync(ct))
            .Select(g => new DashboardValue(g.Name, counts.GetValueOrDefault(g.Id))).ToArray();
    }

    /// <summary>Lädt Anzahl und Liste überfälliger Aufgaben aus für das Konto zugänglichen Aufgabenbereichen.</summary>
    private async Task LoadOverdueTasksAsync(
        DashboardResponse result, Guid organizationId, Guid administratorId, DateOnly today, CancellationToken ct)
    {
        var assignedGroupIds = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.AdministratorId == administratorId &&
                (item.ValidFrom == null || item.ValidFrom <= today) &&
                (item.ValidUntil == null || item.ValidUntil >= today))
            .Select(item => item.GroupId)
            .ToListAsync(ct);
        Guid[] accessibleGroupIds = assignedGroupIds.Count == 0
            ? []
            : await db.Groups.AsNoTracking()
                .Where(group => group.OrganizationId == organizationId && !group.IsDeleted &&
                    assignedGroupIds.Contains(group.GroupId))
                .Select(group => group.GroupId)
                .ToArrayAsync(ct);
        var tasks = db.OrganizationTasks.AsNoTracking().Where(task =>
            task.OrganizationId == organizationId && task.DueAt < today &&
            task.Status != "Done" && task.Status != "Cancelled");
        if (accessibleGroupIds.Length == 0)
            tasks = tasks.Where(task => task.GroupId == null);
        else
            tasks = tasks.Where(task => task.GroupId == null || accessibleGroupIds.Contains(task.GroupId.Value));
        result.OverdueTasks = await tasks.CountAsync(ct);
        result.OverdueTaskList = await tasks
            .OrderBy(task => task.DueAt).ThenBy(task => task.Title).ThenBy(task => task.TaskId)
            .Take(5)
            .Select(task => new DashboardTaskItem(task.TaskId, task.Title, task.DueAt))
            .ToArrayAsync(ct);
    }

    /// <summary>Lädt Anzahl und die nächsten Termine für die direkte Navigation vom Dashboard.</summary>
    private async Task LoadUpcomingEventsAsync(
        DashboardResponse result, Guid organizationId, DateTimeOffset now, CancellationToken ct)
    {
        var events = db.Events.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.CancelledAt == null && item.StartsAt >= now);
        result.UpcomingEvents = await events.CountAsync(ct);
        result.UpcomingEventList = await events
            .OrderBy(item => item.StartsAt).ThenBy(item => item.EventId)
            .Take(5)
            .Select(item => new DashboardEventItem(item.EventId, item.Title, item.StartsAt,
                item.Location != null ? item.Location.Name : null))
            .ToArrayAsync(ct);
    }

    /// <summary>Filtert vor der Begrenzung auf fünf Einträge und lädt keine geänderten Feldwerte.</summary>
    private async Task<DashboardChange[]> RecentChangesAsync(Guid organizationId, TimeZoneInfo zone, bool members,
        bool admin, bool meetings, bool tasks, bool contacts, bool finance, CancellationToken ct)
    {
        var labels = new Dictionary<string, string>();
        if (admin)
        {
            labels["Organization"] = "Vereinsdaten";
            labels["Administrator"] = "Administrationskonto";
            labels["AdministratorInvitation"] = "Einladung";
            labels["Group"] = "Gruppe";
            labels["GroupAssignment"] = "Gruppenzuordnung";
            labels["CustomFieldDefinition"] = "Individuelles Feld";
            labels["Role"] = "Rolle";
        }
        if (members)
        {
            labels["Member"] = "Mitglied";
            labels["MemberAccount"] = "Mitgliederzugang";
            labels["Contribution"] = "Beitrag";
        }
        if (meetings) labels["Meeting"] = "Sitzung";
        if (tasks) labels["Task"] = "Aufgabe";
        if (contacts) labels["Contact"] = "Kontakt";
        if (members && finance && admin) labels["Import"] = "Datenimport";
        var types = labels.Keys.ToArray();
        if (types.Length == 0) return [];
        var rows = await db.AuditEntries.Where(a => a.OrganizationId == organizationId && types.Contains(a.EntityType))
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.AuditEntryId).Take(5)
            .Select(a => new { a.OccurredAt, a.EntityType, a.Action }).ToListAsync(ct);
        return rows.Select(a => new DashboardChange(TimeZoneInfo.ConvertTime(a.OccurredAt, zone),
            labels[a.EntityType] + " · " + (a.Action switch
            {
                "MembershipEnded" => "Austritt erfasst",
                "AdministratorInvited" => "versendet",
                "AdministratorInvitationAccepted" => "aktiviert",
                "DfbNetImported" => "abgeschlossen",
                "TaskCompleted" => "abgeschlossen",
                "TaskAssigned" => "zugewiesen",
                "TaskStatusChanged" => "Status geändert",
                "TaskCommentAdded" => "kommentiert",
                _ when a.Action.EndsWith("Created", StringComparison.Ordinal) => "angelegt",
                _ when a.Action.EndsWith("Deleted", StringComparison.Ordinal) => "gelöscht",
                _ when a.Action.EndsWith("Removed", StringComparison.Ordinal) => "entfernt",
                _ => "geändert"
            }))).ToArray();
    }
}
