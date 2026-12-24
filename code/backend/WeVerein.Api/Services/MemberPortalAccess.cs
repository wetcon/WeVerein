using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Gemeinsame Zugriffs- und Anzeigehilfen für Mitgliederfunktionen der Stufe 13.</summary>
internal static class MemberPortalAccess
{
    /// <summary>Lädt das Mitgliederkonto oder wirft einen Fehler, wenn es nicht existiert.</summary>
    public static async Task<MemberAccount> LoadAccountAsync(
        WeVereinDbContext db, Guid memberAccountId, CancellationToken cancellationToken) =>
        await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item => item.MemberAccountId == memberAccountId,
            cancellationToken) ?? throw new KeyNotFoundException("Mitgliederzugang nicht gefunden.");

    /// <summary>Lädt das aktive, nicht gelöschte Mitglied des Kontos in derselben Organisation.</summary>
    public static async Task<Member> LoadActiveMemberAsync(
        WeVereinDbContext db, MemberAccount account, CancellationToken cancellationToken) =>
        await db.Members.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
            item.MemberId == account.MemberId && !item.IsDeleted && item.Status == "Active", cancellationToken)
        ?? throw new KeyNotFoundException("Mitglied nicht gefunden.");

    /// <summary>Ermittelt die aktuell gültigen Gruppen eines Mitglieds.</summary>
    public static async Task<HashSet<Guid>> ActiveGroupIdsAsync(
        WeVereinDbContext db, Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ids = await db.GroupAssignments.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId &&
            (item.ValidFrom == null || item.ValidFrom <= today) &&
            (item.ValidUntil == null || item.ValidUntil >= today)).Select(item => item.GroupId).ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    /// <summary>Formatiert den Anzeigenamen eines Mitglieds aus Firmen- oder Personendaten.</summary>
    public static string DisplayName(string? firstName, string? lastName, string? companyName) =>
        !string.IsNullOrWhiteSpace(companyName) ? companyName :
        string.Join(" ", new[] { firstName, lastName }.Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } name
            ? name : "Ohne Namen";

    /// <summary>Formatiert den Anzeigenamen eines bereits geladenen Mitglieds.</summary>
    public static string DisplayName(Member member) => DisplayName(member.FirstName, member.LastName, member.CompanyName);

    /// <summary>Prüft, ob eine Sichtbarkeit mit Zielgruppen für die aktuellen Gruppen des Mitglieds gilt.</summary>
    public static bool IsVisible(string visibility, IReadOnlyCollection<Guid> targetGroupIds, HashSet<Guid> groupIds) =>
        visibility == "AllMembers" ||
        (visibility == "Group" && targetGroupIds.Any(groupIds.Contains));

    /// <summary>Prüft eine optionale Zeichenkette und liefert den bereinigten Wert.</summary>
    public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
