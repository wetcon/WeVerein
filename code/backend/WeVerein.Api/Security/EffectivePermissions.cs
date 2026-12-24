using System.Text.Json;
using WeVerein.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Security;

/// <summary>Ermittelt die aktuellen direkten und rollenbasierten Berechtigungen eines Administrationskontos.</summary>
public static class EffectivePermissions
{
    /// <summary>Liest die Berechtigungen ausschließlich aus der zugehörigen Organisation und dem aktuellen Datenbestand.</summary>
    public static async Task<HashSet<string>> GetAsync(
        WeVereinDbContext db, Guid organizationId, Guid administratorId, CancellationToken cancellationToken)
    {
        var directPermissions = await (
                from user in db.Users.AsNoTracking()
                join claim in db.UserClaims.AsNoTracking() on user.Id equals claim.UserId
                where user.OrganizationId == organizationId && user.Id == administratorId &&
                      user.Status == "Active" && claim.ClaimType == "permission" && claim.ClaimValue != null
                select claim.ClaimValue!)
            .ToListAsync(cancellationToken);

        var roleDocuments = await (
                from user in db.Users.AsNoTracking()
                join assignment in db.AdministratorRoleAssignments.AsNoTracking()
                    on new { user.OrganizationId, AdministratorId = user.Id }
                    equals new { assignment.OrganizationId, assignment.AdministratorId }
                join role in db.OrganizationRoles.AsNoTracking()
                    on new { assignment.OrganizationId, assignment.RoleId }
                    equals new { role.OrganizationId, role.RoleId }
                where user.OrganizationId == organizationId && user.Id == administratorId && user.Status == "Active"
                select role.Permissions)
            .ToListAsync(cancellationToken);

        var permissions = new HashSet<string>(directPermissions, StringComparer.Ordinal);
        foreach (var document in roleDocuments)
        {
            var rolePermissions = JsonSerializer.Deserialize<string[]>(document)
                ?? throw new InvalidOperationException("Role permissions must contain a JSON array.");
            permissions.UnionWith(rolePermissions);
        }

        return permissions;
    }
}
