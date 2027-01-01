using System.Globalization;
using WeVerein.Api.Controllers;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Wendet die Listen-, Such- und Auswahlregeln der Mitgliederliste für Anzeige und Sammelaktionen an.</summary>
internal static class MemberListFilter
{
    /// <summary>Enthält die zulässigen Werte des Zugangsstatus-Filters der Mitgliederliste.</summary>
    public static readonly HashSet<string> AllowedAccessStatuses =
    [
        "NoAccount", "InvitationRequired", "Invited", "Active", "Blocked", "WithoutActiveAccess"
    ];

    /// <summary>Löst die sichtbaren Spalten mit dem Standard auf die zugelassene Spaltenmenge auf.</summary>
    public static HashSet<string> ResolveVisibleColumns(string[]? visibleColumns) =>
        (visibleColumns ?? MembersController.DefaultVisibleColumns).ToHashSet(StringComparer.Ordinal);

    /// <summary>Prüft, ob die Gruppenkennung eine nicht gelöschte Gruppe derselben Organisation bezeichnet.</summary>
    public static async Task<bool> IsValidGroupAsync(
        WeVereinDbContext db, Guid organizationId, Guid groupId, CancellationToken cancellationToken) =>
        await db.Groups.AsNoTracking().AnyAsync(group =>
            group.OrganizationId == organizationId && group.GroupId == groupId && !group.IsDeleted,
            cancellationToken);

    /// <summary>Prüft, ob alle übergebenen Ehrungskennungen zum Katalog derselben Organisation gehören.</summary>
    public static async Task<bool> AreValidHonorsAsync(
        WeVereinDbContext db, Guid organizationId, IReadOnlyCollection<Guid> honorIds, CancellationToken cancellationToken)
    {
        if (honorIds.Count == 0) return true;
        var distinctIds = honorIds.Distinct().ToArray();
        var count = await db.Honors.AsNoTracking().CountAsync(honor =>
            honor.OrganizationId == organizationId && distinctIds.Contains(honor.HonorId), cancellationToken);
        return count == distinctIds.Length;
    }

    /// <summary>Filtert Mitglieder einer Organisation nach Status, Zugangsstatus, Gruppe, Ehrungen, Bankverbindung, Zeitraum, Jubiläum und sichtbarer Suche.</summary>
    public static IQueryable<Member> Apply(
        WeVereinDbContext db, Guid organizationId, MemberListQuery request, HashSet<string> visibleColumns, DateOnly today)
    {
        var members = db.Members.AsNoTracking().Where(member => member.OrganizationId == organizationId && !member.IsDeleted);
        if (request.AnniversaryYear is { } anniversaryYear)
        {
            var anniversaryStages = db.AnniversaryStages.AsNoTracking()
                .SingleOrDefault(item => item.OrganizationId == organizationId)
                ?? new AnniversaryStages { OrganizationId = organizationId };
            members = AnniversaryFilter.Apply(members, anniversaryStages, anniversaryYear, request.AnniversaryBasis);
        }
        if (request.Status is { Length: > 0 }) members = members.Where(member => request.Status.Contains(member.Status));
        if (request.MemberType is { Length: > 0 }) members = members.Where(member => request.MemberType.Contains(member.MemberType));
        if (request.HasNoBankAccount is { } hasNoBankAccount)
            members = members.Where(member => member.HasNoBankAccount == hasNoBankAccount);
        if (request.HonorIds is { Length: > 0 })
        {
            var honorIds = request.HonorIds.Distinct().ToArray();
            members = members.Where(member => db.MemberHonors.Any(assignment =>
                assignment.OrganizationId == organizationId && assignment.MemberId == member.MemberId &&
                honorIds.Contains(assignment.HonorId)));
        }
        if (request.EntryDateFrom is not null) members = members.Where(member => member.EntryDate >= request.EntryDateFrom);
        if (request.EntryDateTo is not null) members = members.Where(member => member.EntryDate <= request.EntryDateTo);
        if (!string.IsNullOrEmpty(request.AccessStatus)) members = ApplyAccessStatus(db, organizationId, members, request.AccessStatus);
        if (request.GroupId is { } groupId)
            members = members.Where(member => db.GroupAssignments.Any(assignment =>
                assignment.OrganizationId == organizationId && assignment.GroupId == groupId &&
                assignment.MemberId == member.MemberId &&
                (assignment.ValidFrom == null || assignment.ValidFrom <= today) &&
                (assignment.ValidUntil == null || assignment.ValidUntil >= today)));
        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var dateSearch = DateOnly.TryParse(search, CultureInfo.GetCultureInfo("de-DE"), out var germanDate) ||
                             DateOnly.TryParse(search, CultureInfo.InvariantCulture, out germanDate)
                ? germanDate : (DateOnly?)null;
            var normalizedSearch = search.ToLowerInvariant();
            members = members.Where(member =>
                (visibleColumns.Contains("firstName") && member.FirstName != null && member.FirstName.ToLower().Contains(normalizedSearch)) ||
                (visibleColumns.Contains("lastName") && member.LastName != null && member.LastName.ToLower().Contains(normalizedSearch)) ||
                (visibleColumns.Contains("companyName") && member.CompanyName != null && member.CompanyName.ToLower().Contains(normalizedSearch)) ||
                (visibleColumns.Contains("primaryEmail") && member.PrimaryEmail != null && member.PrimaryEmail.ToLower().Contains(normalizedSearch)) ||
                (visibleColumns.Contains("status") && member.Status.ToLower().Contains(normalizedSearch)) ||
                (visibleColumns.Contains("memberNumber") && member.MemberNumber != null && member.MemberNumber.Value.ToString().Contains(normalizedSearch)) ||
                (visibleColumns.Contains("entryDate") && dateSearch != null && member.EntryDate == dateSearch) ||
                (visibleColumns.Contains("exitDate") && dateSearch != null && member.ExitDate == dateSearch));
        }
        return members;
    }

    /// <summary>Filtert Mitglieder nach dem aus dem verknüpften Mitgliederkonto abgeleiteten Zugangsstatus.</summary>
    private static IQueryable<Member> ApplyAccessStatus(
        WeVereinDbContext db, Guid organizationId, IQueryable<Member> members, string accessStatus) => accessStatus switch
        {
            "NoAccount" => members.Where(member => !db.MemberAccounts.Any(account =>
                account.OrganizationId == organizationId && account.MemberId == member.MemberId)),
            "InvitationRequired" => members.Where(member => db.MemberAccounts.Any(account =>
                account.OrganizationId == organizationId && account.MemberId == member.MemberId &&
                !account.IsBlocked && account.VerifiedAt == null && account.InvitationHash == null)),
            "Invited" => members.Where(member => db.MemberAccounts.Any(account =>
                account.OrganizationId == organizationId && account.MemberId == member.MemberId &&
                !account.IsBlocked && account.VerifiedAt == null && account.InvitationHash != null)),
            "Active" => members.Where(member => db.MemberAccounts.Any(account =>
                account.OrganizationId == organizationId && account.MemberId == member.MemberId &&
                !account.IsBlocked && account.VerifiedAt != null)),
            "Blocked" => members.Where(member => db.MemberAccounts.Any(account =>
                account.OrganizationId == organizationId && account.MemberId == member.MemberId && account.IsBlocked)),
            "WithoutActiveAccess" => members.Where(member => !db.MemberAccounts.Any(account =>
                account.OrganizationId == organizationId && account.MemberId == member.MemberId &&
                (account.IsBlocked || account.VerifiedAt != null))),
            _ => throw new ArgumentException("Der Zugangsstatus ist ungültig.")
        };

    /// <summary>Löst eine Auswahl über Einzelkennungen oder alle gefilterten Mitglieder mit Ausschlüssen in Mitglieder auf.</summary>
    public static async Task<List<Member>> SelectAsync(
        WeVereinDbContext db, Guid organizationId, MemberListQuery filter, IReadOnlyList<Guid>? memberIds,
        bool selectAll, IReadOnlyList<Guid>? excludedMemberIds, CancellationToken cancellationToken)
    {
        var members = await QuerySelectionAsync(db, organizationId, filter, memberIds, selectAll,
            excludedMemberIds, cancellationToken);
        return await members.OrderBy(item => item.MemberId).ToListAsync(cancellationToken);
    }

    /// <summary>Erstellt die Abfrage für die gewählten Mitglieder, damit Aufrufer benötigte Felder gezielt abrufen können.</summary>
    public static async Task<IQueryable<Member>> QuerySelectionAsync(
        WeVereinDbContext db, Guid organizationId, MemberListQuery filter, IReadOnlyList<Guid>? memberIds,
        bool selectAll, IReadOnlyList<Guid>? excludedMemberIds, CancellationToken cancellationToken)
    {
        var today = filter.GroupId is null ? default : await OrganizationClock.GetLocalTodayAsync(db, organizationId, cancellationToken);
        var members = Apply(db, organizationId, filter, ResolveVisibleColumns(filter.VisibleColumns), today);
        if (selectAll)
        {
            if (excludedMemberIds is { Count: > 0 })
            {
                var excluded = excludedMemberIds.ToArray();
                members = members.Where(item => !excluded.Contains(item.MemberId));
            }
        }
        else
        {
            var ids = memberIds!.ToArray();
            members = members.Where(item => ids.Contains(item.MemberId));
        }
        return members;
    }
}
