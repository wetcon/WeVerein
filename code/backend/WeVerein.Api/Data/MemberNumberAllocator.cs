using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Data;

/// <summary>Vergibt innerhalb der Organisationsschreibtransaktion dauerhafte Mitgliedsnummern.</summary>
public static class MemberNumberAllocator
{
    /// <summary>Reserviert die nächste Nummer im Vereinsnummernkreis für ein neu angelegtes Mitglied.</summary>
    public static async Task AssignAsync(WeVereinDbContext db, Member member, CancellationToken cancellationToken)
    {
        var organization = db.Organizations.Local.FirstOrDefault(item => item.OrganizationId == member.OrganizationId)
            ?? await db.Organizations.SingleAsync(item => item.OrganizationId == member.OrganizationId, cancellationToken);
        member.MemberNumber = organization.NextMemberNumber;
        organization.NextMemberNumber = checked(organization.NextMemberNumber + 1);
    }
}
