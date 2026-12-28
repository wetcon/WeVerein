using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace WeVerein.Api.Services;

public sealed partial class AdministrationService
{
    private const string RoleManagementPermission = "roles.manage";
    private static readonly string[] RoleAccessPermissions =
        ["administration.read", "administration.write", RoleManagementPermission];

    /// <summary>Neue Kursrechte, die ein Konto mit Rollenverwaltungsrecht einmalig über Rollen zuweisen darf, auch wenn es sie noch nicht besitzt.</summary>
    private static readonly string[] SelfAssignableCoursePermissions = ["courses.read", "courses.write"];

    /// <summary>Sperrt Änderungen an Berechtigungen derselben Organisation bis zum Transaktionsende.</summary>
    private async Task<IDbContextTransaction?> LockOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
            return null;
        if (!db.Database.IsSqlite())
            throw new InvalidOperationException("Die Berechtigungsverwaltung erfordert SQLite.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var affected = await db.Database.ExecuteSqlAsync(
                $"UPDATE \"Organizations\" SET \"OrganizationId\" = \"OrganizationId\" WHERE \"OrganizationId\" = {organizationId}",
                cancellationToken);
            if (affected != 1)
                throw new InvalidOperationException("Die Organisation wurde nicht gefunden.");
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    /// <summary>Prüft die für die Aktion benötigten Rechte nach Erhalt der Organisationssperre erneut.</summary>
    private async Task<HashSet<string>> RequireActorAsync(
        Guid organizationId, Guid actorId, bool requiresRoleManagement, CancellationToken cancellationToken)
    {
        var permissions = await EffectivePermissions.GetAsync(db, organizationId, actorId, cancellationToken);
        if (!permissions.Contains("administration.read") || !permissions.Contains("administration.write") ||
            (requiresRoleManagement && !permissions.Contains(RoleManagementPermission)))
            throw new UnauthorizedAccessException("Die erforderliche Berechtigung fehlt.");
        return permissions;
    }

    /// <summary>Verweigert die Änderung oder Zuweisung von Rechten oberhalb der eigenen Berechtigungen; Kursrechte darf ein Rollenverwalter zur Einführung selbst vergeben.</summary>
    private static void RequireOwnedPermissions(IEnumerable<string> required, HashSet<string> actorPermissions)
    {
        if (required.Any(permission => !actorPermissions.Contains(permission) &&
            !(actorPermissions.Contains(RoleManagementPermission) &&
              SelfAssignableCoursePermissions.Contains(permission, StringComparer.Ordinal))))
            throw new UnauthorizedAccessException("Sie dürfen nur eigene Berechtigungen verwalten.");
    }

    /// <summary>Prüft den geplanten Datenstand auf mindestens ein aktives, zugriffsberechtigtes Rollenverwaltungskonto.</summary>
    private async Task EnsureRoleAdministratorRemainsAsync(
        Guid organizationId, Guid? changedRoleId, IReadOnlyCollection<string>? changedRolePermissions,
        Guid? changedAdministratorId, string? changedStatus, IReadOnlyCollection<Guid>? changedRoleIds,
        bool? directRoleManagementPermission, CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking().Where(user => user.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        var assignments = await db.AdministratorRoleAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var roles = await db.OrganizationRoles.AsNoTracking()
            .Where(role => role.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var ids = users.Select(user => user.Id).ToArray();
        var claims = await db.UserClaims.AsNoTracking()
            .Where(claim => ids.Contains(claim.UserId) && claim.ClaimType == "permission" && claim.ClaimValue != null)
            .ToListAsync(cancellationToken);
        var rolePermissions = roles.ToDictionary(role => role.RoleId, role => DeserializePermissions(role.Permissions));
        if (changedRoleId is { } roleId && changedRolePermissions is not null)
            rolePermissions[roleId] = changedRolePermissions.ToArray();

        foreach (var user in users)
        {
            var changed = user.Id == changedAdministratorId;
            if ((changed ? changedStatus ?? user.Status : user.Status) != "Active" ||
                user.LockoutEnd > DateTimeOffset.UtcNow && !(changed && changedStatus == "Active"))
                continue;
            var permissions = claims.Where(claim => claim.UserId == user.Id)
                .Select(claim => claim.ClaimValue!).ToHashSet(StringComparer.Ordinal);
            if (changed && directRoleManagementPermission is { } direct)
            {
                if (direct) permissions.Add(RoleManagementPermission);
                else permissions.Remove(RoleManagementPermission);
            }
            var roleIds = changed && changedRoleIds is not null
                ? changedRoleIds
                : assignments.Where(item => item.AdministratorId == user.Id).Select(item => item.RoleId);
            foreach (var assignedRoleId in roleIds)
                if (rolePermissions.TryGetValue(assignedRoleId, out var granted))
                    permissions.UnionWith(granted);
            if (RoleAccessPermissions.All(permissions.Contains))
                return;
        }
        throw new AdministrationConflictException("Mindestens ein aktives Konto muss weiterhin Rollen verwalten können.");
    }

    /// <summary>Liest eine gültige Liste von Rollenberechtigungen ohne stillschweigende Fehlerbehandlung.</summary>
    private static string[] DeserializePermissions(string permissions) =>
        JsonSerializer.Deserialize<string[]>(permissions)
        ?? throw new InvalidOperationException("Die Rollenberechtigungen sind ungültig.");

    /// <summary>Zeigt die Auswirkungen einer beantragten Rollenänderung unter aktueller Rechteprüfung.</summary>
    public async Task<RoleChangePreview?> PreviewRoleAsync(
        Guid organizationId, Guid actorId, Guid roleId, RoleRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(organizationId, actorId, true, cancellationToken);
        ValidateRole(request);
        var role = await db.OrganizationRoles.AsNoTracking().SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.RoleId == roleId, cancellationToken);
        if (role is null) return null;
        if (role.IsSystemRole) throw new AdministrationConflictException("Systemrollen können nicht geändert werden.");
        RequireOwnedPermissions(DeserializePermissions(role.Permissions).Concat(request.Permissions), actorPermissions);
        var preview = await BuildRolePreviewAsync(role, actorId, request, cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return preview;
    }

    /// <summary>Löscht eine bestätigte Rolle, wenn sie nicht mehr verwendet wird und der Akteur dazu berechtigt ist.</summary>
    public async Task<bool> DeleteRoleAsync(
        Guid organizationId, Guid actorId, Guid roleId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new AdministrationConflictException("Das Löschen muss ausdrücklich bestätigt werden.");
        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(organizationId, actorId, true, cancellationToken);
        var role = await db.OrganizationRoles.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.RoleId == roleId, cancellationToken);
        if (role is null) return false;
        if (role.IsSystemRole) throw new AdministrationConflictException("Systemrollen können nicht gelöscht werden.");
        var permissions = DeserializePermissions(role.Permissions);
        RequireOwnedPermissions(permissions, actorPermissions);
        if (await db.AdministratorRoleAssignments.AnyAsync(
                item => item.OrganizationId == organizationId && item.RoleId == roleId, cancellationToken) ||
            (await PendingInvitationsAsync(organizationId, DateTimeOffset.UtcNow, cancellationToken))
                .Any(item => InvitationRoles(item).Contains(roleId)))
            throw new AdministrationConflictException("Die Rolle wird noch von Konten oder offenen Einladungen verwendet.");
        db.OrganizationRoles.Remove(role);
        AddRoleAudit(organizationId, actorId, roleId, "RoleDeleted", permissions, []);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Zieht eine gültige Einladung unter Prüfung der darin enthaltenen Rollen zurück.</summary>
    public async Task<bool> RevokeInvitationAsync(
        Guid organizationId, Guid actorId, Guid invitationId, CancellationToken cancellationToken)
    {
        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(organizationId, actorId, false, cancellationToken);
        var invitation = await db.AdministratorInvitations.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.AdministratorInvitationId == invitationId, cancellationToken);
        if (invitation is null || invitation.AcceptedAt is not null || invitation.ExpiresAt <= DateTimeOffset.UtcNow)
            return false;
        var roleIds = InvitationRoles(invitation);
        if (roleIds.Length > 0)
        {
            if (!actorPermissions.Contains(RoleManagementPermission))
                throw new UnauthorizedAccessException("Die Berechtigung zur Rollenverwaltung fehlt.");
            var roles = await db.OrganizationRoles.AsNoTracking()
                .Where(role => role.OrganizationId == organizationId && roleIds.Contains(role.RoleId))
                .ToListAsync(cancellationToken);
            if (roles.Count != roleIds.Distinct().Count())
                throw new AdministrationConflictException("Eine Rolle der Einladung ist nicht verfügbar.");
            RequireOwnedPermissions(roles.SelectMany(role => DeserializePermissions(role.Permissions)), actorPermissions);
        }
        db.AdministratorInvitations.Remove(invitation);
        AddAudit(organizationId, actorId, "AdministratorInvitation", invitationId, "AdministratorInvitationRevoked");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Ermittelt offene Einladungen der Organisation zum angegebenen Zeitpunkt.</summary>
    private async Task<List<AdministratorInvitation>> PendingInvitationsAsync(
        Guid organizationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var invitations = await db.AdministratorInvitations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.AcceptedAt == null)
            .ToListAsync(cancellationToken);
        return invitations.Where(item => item.ExpiresAt > now).ToList();
    }

    /// <summary>Liest die Rollen einer Einladung und weist beschädigte Daten ausdrücklich zurück.</summary>
    private static Guid[] InvitationRoles(AdministratorInvitation invitation) =>
        JsonSerializer.Deserialize<Guid[]>(invitation.RoleIds)
        ?? throw new InvalidOperationException("Die Rollen der Einladung sind ungültig.");

    /// <summary>Erstellt eine reproduzierbare Vorschau einschließlich aller für die Bestätigung relevanten Daten.</summary>
    private async Task<RoleChangePreview> BuildRolePreviewAsync(
        OrganizationRole role, Guid actorId, RoleRequest request, CancellationToken cancellationToken)
    {
        var existing = DeserializePermissions(role.Permissions);
        var added = request.Permissions.Except(existing, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var removed = existing.Except(request.Permissions, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var accounts = await (
            from assignment in db.AdministratorRoleAssignments.AsNoTracking()
            join user in db.Users.AsNoTracking() on assignment.AdministratorId equals user.Id
            where assignment.OrganizationId == role.OrganizationId && assignment.RoleId == role.RoleId &&
                  user.OrganizationId == role.OrganizationId
            orderby user.Id
            select new RoleAffectedAccount(user.Id, user.Email ?? ""))
            .ToArrayAsync(cancellationToken);
        var invitations = (await PendingInvitationsAsync(role.OrganizationId, DateTimeOffset.UtcNow, cancellationToken))
            .Where(item => InvitationRoles(item).Contains(role.RoleId))
            .OrderBy(item => item.AdministratorInvitationId)
            .Select(item => new RoleAffectedInvitation(item.AdministratorInvitationId, item.Email, item.ExpiresAt))
            .ToArray();
        var revision = await db.AuditEntries.AsNoTracking().CountAsync(entry =>
            entry.OrganizationId == role.OrganizationId &&
            (entry.Action == "RoleCreated" || entry.Action == "RoleDeleted" || entry.Action == "PermissionChanged" ||
             entry.Action == "AdministratorUpdated" || entry.Action == "AdministratorInvited" ||
             entry.Action == "AdministratorInvitationAccepted" || entry.Action == "AdministratorInvitationRevoked" ||
             entry.Action == "AdministratorDeleted"),
            cancellationToken);
        var state = JsonSerializer.Serialize(new
        {
            role.OrganizationId, role.RoleId, role.Name, role.IsSystemRole, actorId, revision,
            Existing = existing.Order(StringComparer.Ordinal).ToArray(),
            ProposedName = request.Name.Trim(),
            Proposed = request.Permissions.Order(StringComparer.Ordinal).ToArray(),
            Accounts = accounts, Invitations = invitations
        });
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
        var token = dataProtection.CreateProtector("WeVerein.RoleChangePreview.v1").Protect(digest);
        return new RoleChangePreview(token, added, removed, accounts, invitations);
    }

    /// <summary>Prüft die serverseitig geschützte Vorschau auf Unverfälschtheit und Aktualität.</summary>
    private bool IsCurrentPreview(string? suppliedToken, string currentToken)
    {
        if (string.IsNullOrWhiteSpace(suppliedToken)) return false;
        var protector = dataProtection.CreateProtector("WeVerein.RoleChangePreview.v1");
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(protector.Unprotect(suppliedToken)),
                Encoding.UTF8.GetBytes(protector.Unprotect(currentToken)));
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Protokolliert die tatsächlich hinzugefügten und entfernten Rollenberechtigungen.</summary>
    private void AddRoleAudit(Guid organizationId, Guid actorId, Guid roleId, string action,
        IEnumerable<string> before, IEnumerable<string> after)
    {
        var previous = before.ToArray();
        var next = after.ToArray();
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            Action = action, EntityType = "Role", EntityId = roleId, OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = JsonSerializer.Serialize(new
            {
                Added = next.Except(previous, StringComparer.Ordinal).ToArray(),
                Removed = previous.Except(next, StringComparer.Ordinal).ToArray()
            })
        });
    }
}
