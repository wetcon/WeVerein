using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet organisationsgebundene Einstellungen und Administrationsdaten.</summary>
public sealed partial class AdministrationService(
    WeVereinDbContext db,
    UserManager<Administrator> userManager,
    IDataProtectionProvider dataProtection,
    AdministrationInvitationMailer? invitationMailer = null)
{
    private static readonly string[] DefaultWidgets =
        ["activeMembers", "entries", "exits", "history", "groups", "changes", "attention"];
    private static readonly string[] AvailableWidgets =
        [.. DefaultWidgets, "formerMembers", "upcomingEvents", "overdueTasks", "contributions"];

    private static readonly string[] AvailablePermissions =
    [
        "administration.read", "administration.write", "roles.manage", "audit.read", "notifications.read", "tasks.read", "tasks.write",
        "files.read", "files.write", "courses.read", "courses.write",
        "members.read", "members.write", "meetings.read", "meetings.write",
        "contacts.read", "contacts.write", "communications.read", "communications.write", "finance.read", "finance.write"
    ];

    /// <summary>Liefert die vollständige Liste der unterstützten Berechtigungen für Rollen und die Ersteinrichtung.</summary>
    public static IReadOnlyList<string> SupportedPermissions => AvailablePermissions;

    public async Task<OrganizationResponse?> GetOrganizationAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var item = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        return item is null
            ? null
            : new OrganizationResponse(
                item.OrganizationId, item.Name, item.Abbreviation, item.LegalName,
                item.Address, item.ContactEmail, item.TimeZone, item.Language,
                JsonDocument.Parse(item.Settings).RootElement.Clone());
    }

    public async Task<OrganizationResponse?> UpdateOrganizationAsync(
        Guid organizationId,
        Guid actorId,
        OrganizationUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId, cancellationToken);
        if (organization is null)
        {
            return null;
        }

        if (request.Settings is { } requestedSettings &&
            !OrganizationSettings.AllowsOrganizationMembers(requestedSettings.GetRawText()) &&
            await db.Members.AnyAsync(
                item => item.OrganizationId == organizationId && !item.IsDeleted && item.MemberType == "Company",
                cancellationToken))
        {
            throw new InvalidOperationException(
                "Die Option „Organisationen als Mitglieder zulassen“ kann nicht deaktiviert werden, solange Mitglieder vom Typ Organisation vorhanden sind.");
        }

        if (request.Name is not null) organization.Name = request.Name.Trim();
        if (request.Abbreviation is not null)
        {
            var abbreviation = Normalize(request.Abbreviation);
            if (abbreviation is not null && await db.Organizations.AnyAsync(
                    item => item.OrganizationId != organizationId &&
                            item.Abbreviation != null &&
                            item.Abbreviation.ToLower() == abbreviation.ToLower(),
                    cancellationToken))
            {
                throw new InvalidOperationException("The abbreviation is already in use.");
            }

            organization.Abbreviation = abbreviation;
        }

        if (request.LegalName is not null) organization.LegalName = Normalize(request.LegalName);
        if (request.Address is not null) organization.Address = Normalize(request.Address);
        if (request.ContactEmail is not null) organization.ContactEmail = Normalize(request.ContactEmail);
        if (request.TimeZone is not null) organization.TimeZone = request.TimeZone;
        if (request.Language is not null) organization.Language = request.Language;
        if (request.Settings is { } settings) organization.Settings = settings.GetRawText();

        AddAudit(organizationId, actorId, "Organization", organizationId, "OrganizationUpdated");
        await db.SaveChangesAsync(cancellationToken);
        return await GetOrganizationAsync(organizationId, cancellationToken);
    }

    /// <summary>Lists unaccepted invitations that have not expired for the specified organization.</summary>
    public async Task<IReadOnlyList<AdministratorInvitationListItem>> ListInvitationsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var invitations = await db.AdministratorInvitations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.AcceptedAt == null)
            .OrderBy(item => item.Email)
            .ToListAsync(cancellationToken);
        return invitations.Where(item => item.ExpiresAt > now)
            .Select(item => new AdministratorInvitationListItem(
                item.AdministratorInvitationId, item.Email, item.ExpiresAt, InvitationRoles(item))).ToArray();
    }

    /// <summary>Listet Konten mit ihren Rollen und dem direkt vergebenen Rollenverwaltungsrecht.</summary>
    public async Task<IReadOnlyList<AdministratorResponse>> ListAdministratorsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var administrators = await db.Users.AsNoTracking()
            .Where(user => user.OrganizationId == organizationId && user.Status != "Deleted")
            .OrderBy(user => user.Email)
            .ToListAsync(cancellationToken);
        var ids = administrators.Select(user => user.Id).ToArray();
        var assignments = await db.AdministratorRoleAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && ids.Contains(item.AdministratorId))
            .ToListAsync(cancellationToken);
        var groupAssignments = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                           item.AdministratorId != null && ids.Contains(item.AdministratorId.Value))
            .ToListAsync(cancellationToken);
        var directRoleManagers = await db.UserClaims.AsNoTracking()
            .Where(item => ids.Contains(item.UserId) && item.ClaimType == "permission" &&
                           item.ClaimValue == RoleManagementPermission)
            .Select(item => item.UserId).ToListAsync(cancellationToken);

        return administrators.Select(user => new AdministratorResponse(
            user.Id,
            user.Email ?? "",
            user.FirstName,
            user.LastName,
            user.Status,
            user.LastLoginAt,
            assignments.Where(item => item.AdministratorId == user.Id)
                .Select(item => item.RoleId).ToArray(),
            groupAssignments.Where(item => item.AdministratorId == user.Id)
                .Select(item => item.GroupId).ToArray(),
            directRoleManagers.Contains(user.Id))).ToArray();
    }

    /// <summary>Creates a unique, organization-scoped invitation and records the action.</summary>
    public async Task<AdministratorInvitationResponse> InviteAdministratorAsync(
        Guid organizationId,
        Guid actorId,
        AdministratorInvitationRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(
            organizationId, actorId, (request.RoleIds?.Count ?? 0) > 0, cancellationToken);
        var email = request.Email!.Trim();
        var normalizedEmail = userManager.NormalizeEmail(email)!;
        if (await db.Users.AnyAsync(user =>
                user.OrganizationId == organizationId && user.NormalizedEmail == normalizedEmail &&
                user.Status != "Deleted",
                cancellationToken))
        {
            throw new AdministrationConflictException("An administrator with this email already exists.");
        }

        var now = DateTimeOffset.UtcNow;
        var pendingInvitations = await db.AdministratorInvitations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.AcceptedAt == null)
            .ToListAsync(cancellationToken);
        if (pendingInvitations.Any(item =>
                string.Equals(item.Email, email, StringComparison.OrdinalIgnoreCase) &&
                item.ExpiresAt > now))
        {
            throw new AdministrationConflictException("A valid invitation already exists for this email.");
        }

        var roleIds = request.RoleIds ?? [];
        if (roleIds.Count > 0 && await db.OrganizationRoles.CountAsync(
                role => role.OrganizationId == organizationId && roleIds.Contains(role.RoleId),
                cancellationToken) != roleIds.Distinct().Count())
        {
            throw new AdministrationConflictException("One or more selected roles are not available in this organization.");
        }
        var invitedRoles = await db.OrganizationRoles.AsNoTracking()
            .Where(role => role.OrganizationId == organizationId && roleIds.Contains(role.RoleId))
            .ToListAsync(cancellationToken);
        RequireOwnedPermissions(invitedRoles.SelectMany(role => DeserializePermissions(role.Permissions)), actorPermissions);

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var invitation = new AdministratorInvitation
        {
            AdministratorInvitationId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Email = email,
            FirstName = Normalize(request.FirstName),
            LastName = Normalize(request.LastName),
            InvitedBy = actorId,
            TokenHash = HashToken(token),
            RoleIds = JsonSerializer.Serialize(roleIds.Distinct()),
            ExpiresAt = now.AddDays(7)
        };
        db.AdministratorInvitations.Add(invitation);
        AddAudit(organizationId, actorId, "AdministratorInvitation",
            invitation.AdministratorInvitationId, "AdministratorInvited");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            await transaction.DisposeAsync();
        }

        var emailSent = false;
        if (invitationMailer is not null)
        {
            emailSent = await invitationMailer.SendAsync(new AdministratorInvitationMailJob(
                invitation.OrganizationId, invitation.AdministratorInvitationId, invitation.Email,
                invitation.FirstName, invitation.LastName, token, invitation.ExpiresAt), cancellationToken);
        }
        return new AdministratorInvitationResponse(
            invitation.AdministratorInvitationId, invitation.Email, invitation.ExpiresAt, token, emailSent);
    }

    /// <summary>Nimmt eine Einladung und ihre Rollen innerhalb einer Organisationstransaktion an.</summary>
    public async Task<bool> AcceptAdministratorInvitationAsync(
        AdministratorInvitationAcceptanceRequest request,
        CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(request.Token!);
        var existing = await db.AdministratorInvitations.AsNoTracking().SingleOrDefaultAsync(
            item => item.TokenHash == tokenHash, cancellationToken);
        if (existing is null) return false;
        await using var transaction = await LockOrganizationAsync(existing.OrganizationId, cancellationToken);
        var invitation = await db.AdministratorInvitations.SingleOrDefaultAsync(
            item => item.TokenHash == tokenHash, cancellationToken);
        if (invitation is null || invitation.AcceptedAt is not null ||
            invitation.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return false;
        }

        if (await db.Users.AnyAsync(user =>
                user.OrganizationId == invitation.OrganizationId &&
                user.NormalizedEmail == userManager.NormalizeEmail(invitation.Email) &&
                user.Status != "Deleted", cancellationToken))
        {
            throw new AdministrationConflictException("An account with this email already exists.");
        }

        var administrator = new Administrator
        {
            Id = Guid.NewGuid(),
            OrganizationId = invitation.OrganizationId,
            UserName = invitation.Email,
            Email = invitation.Email,
            EmailConfirmed = true,
            FirstName = invitation.FirstName,
            LastName = invitation.LastName,
            Status = "Active"
        };
        var createResult = await userManager.CreateAsync(administrator, request.Password!);
        if (!createResult.Succeeded)
        {
            throw new AdministrationConflictException(string.Join("; ", createResult.Errors.Select(error => error.Description)));
        }

        var roleIds = JsonSerializer.Deserialize<Guid[]>(invitation.RoleIds) ?? [];
        if (roleIds.Length > 0 && await db.OrganizationRoles.CountAsync(
                role => role.OrganizationId == invitation.OrganizationId && roleIds.Contains(role.RoleId),
                cancellationToken) != roleIds.Distinct().Count())
        {
            throw new AdministrationConflictException("One or more invited roles are no longer available.");
        }
        foreach (var roleId in roleIds)
        {
            db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
            {
                OrganizationId = invitation.OrganizationId,
                AdministratorId = administrator.Id,
                RoleId = roleId
            });
        }

        invitation.AcceptedAt = DateTimeOffset.UtcNow;
        AddAudit(invitation.OrganizationId, invitation.InvitedBy, "Administrator",
            administrator.Id, "AdministratorInvitationAccepted");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Ändert ein Konto und prüft gleichzeitig Berechtigungsgrenzen und Aussperrschutz.</summary>
    public async Task<AdministratorResponse?> UpdateAdministratorAsync(
        Guid organizationId,
        Guid actorId,
        Guid administratorId,
        AdministratorUpdateRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(organizationId, actorId, false, cancellationToken);
        var administrator = await db.Users.SingleOrDefaultAsync(
            user => user.OrganizationId == organizationId && user.Id == administratorId && user.Status != "Deleted",
            cancellationToken);
        if (administrator is null)
        {
            return null;
        }

        var currentAssignments = await db.AdministratorRoleAssignments.Where(item =>
                item.OrganizationId == organizationId && item.AdministratorId == administratorId)
            .ToListAsync(cancellationToken);
        var currentRoleIds = currentAssignments.Select(item => item.RoleId).ToHashSet();
        var requestedRoleIds = request.RoleIds?.Distinct().ToArray();
        var changedRoleIds = requestedRoleIds is null
            ? []
            : currentRoleIds.Except(requestedRoleIds).Concat(requestedRoleIds.Except(currentRoleIds)).ToArray();
        var directClaims = await db.UserClaims.Where(claim => claim.UserId == administratorId &&
            claim.ClaimType == "permission" && claim.ClaimValue == RoleManagementPermission).ToListAsync(cancellationToken);
        var directChanged = request.HasDirectRoleManagementPermission is { } direct &&
            direct != (directClaims.Count > 0);
        if (changedRoleIds.Length > 0 || directChanged)
        {
            if (!actorPermissions.Contains(RoleManagementPermission))
                throw new UnauthorizedAccessException("Die Berechtigung zur Rollenverwaltung fehlt.");
            var affectedRoles = await db.OrganizationRoles.AsNoTracking()
                .Where(role => role.OrganizationId == organizationId && changedRoleIds.Contains(role.RoleId))
                .ToListAsync(cancellationToken);
            if (affectedRoles.Count != changedRoleIds.Length)
                throw new AdministrationConflictException("Eine ausgewählte Rolle ist nicht verfügbar.");
            RequireOwnedPermissions(affectedRoles.SelectMany(role => DeserializePermissions(role.Permissions)), actorPermissions);
        }
        if (request.Status is not null || changedRoleIds.Length > 0 || directChanged)
            await EnsureRoleAdministratorRemainsAsync(organizationId, null, null, administratorId, request.Status,
                requestedRoleIds, request.HasDirectRoleManagementPermission, cancellationToken);

        if (request.FirstName is not null) administrator.FirstName = Normalize(request.FirstName);
        if (request.LastName is not null) administrator.LastName = Normalize(request.LastName);
        if (request.Status is not null)
        {
            administrator.Status = request.Status;
            if (request.Status == "Inactive")
            {
                administrator.LockoutEnd = DateTimeOffset.MaxValue;
            }
            else
            {
                administrator.LockoutEnd = null;
            }
        }

        if (request.RoleIds is not null)
        {
            var roleIds = request.RoleIds.Distinct().ToArray();
            if (await db.OrganizationRoles.CountAsync(
                    role => role.OrganizationId == organizationId && roleIds.Contains(role.RoleId),
                    cancellationToken) != roleIds.Length)
            {
                throw new AdministrationConflictException("One or more selected roles are not available in this organization.");
            }

            db.AdministratorRoleAssignments.RemoveRange(currentAssignments.Where(item => !roleIds.Contains(item.RoleId)));
            db.AdministratorRoleAssignments.AddRange(roleIds.Except(currentRoleIds).Select(roleId =>
                new AdministratorRoleAssignment
                {
                    OrganizationId = organizationId,
                    AdministratorId = administratorId,
                    RoleId = roleId
                }));
        }
        if (directChanged && request.HasDirectRoleManagementPermission == false)
            db.UserClaims.RemoveRange(directClaims);
        else if (directChanged)
            db.UserClaims.Add(new Microsoft.AspNetCore.Identity.IdentityUserClaim<Guid>
            {
                UserId = administratorId, ClaimType = "permission", ClaimValue = RoleManagementPermission
            });

        AddAudit(organizationId, actorId, "Administrator", administratorId, "AdministratorUpdated");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);

        var roleIdsForResponse = await db.AdministratorRoleAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.AdministratorId == administratorId)
            .Select(item => item.RoleId)
            .ToArrayAsync(cancellationToken);
        var groupIdsForResponse = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                           item.AdministratorId == administratorId)
            .Select(item => item.GroupId)
            .ToArrayAsync(cancellationToken);
        return ToResponse(administrator, roleIdsForResponse, groupIdsForResponse,
            request.HasDirectRoleManagementPermission ?? directClaims.Count > 0);
    }

    /// <summary>Markiert ein Administrationskonto als gelöscht, entzieht Zuordnungen und beendet bestehende Sitzungen.</summary>
    public async Task<bool> DeleteAdministratorAsync(
        Guid organizationId,
        Guid actorId,
        Guid administratorId,
        CancellationToken cancellationToken)
    {
        if (actorId == administratorId)
        {
            throw new AdministrationConflictException("Das eigene Administrationskonto kann nicht gelöscht werden.");
        }

        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(organizationId, actorId, false, cancellationToken);
        var administrator = await db.Users.SingleOrDefaultAsync(
            user => user.OrganizationId == organizationId && user.Id == administratorId && user.Status != "Deleted",
            cancellationToken);
        if (administrator is null)
        {
            return false;
        }

        var roleAssignments = await db.AdministratorRoleAssignments
            .Where(item => item.OrganizationId == organizationId && item.AdministratorId == administratorId)
            .ToListAsync(cancellationToken);
        var userClaims = await db.UserClaims
            .Where(claim => claim.UserId == administratorId)
            .ToListAsync(cancellationToken);
        var permissionClaims = userClaims
            .Where(claim => claim.ClaimType == "permission" && claim.ClaimValue != null)
            .ToList();
        var roleIds = roleAssignments.Select(item => item.RoleId).Distinct().ToArray();
        var roles = new List<OrganizationRole>();
        if (roleIds.Length > 0)
        {
            roles.AddRange(await db.OrganizationRoles.AsNoTracking()
                .Where(role => role.OrganizationId == organizationId && roleIds.Contains(role.RoleId))
                .ToListAsync(cancellationToken));
        }

        if (administrator.Status == "Active")
        {
            var targetPermissions = permissionClaims.Select(claim => claim.ClaimValue!).ToHashSet(StringComparer.Ordinal);
            foreach (var role in roles)
            {
                targetPermissions.UnionWith(DeserializePermissions(role.Permissions));
            }
            if (RoleAccessPermissions.All(targetPermissions.Contains))
            {
                await EnsureRoleAdministratorRemainsAsync(
                    organizationId, null, null, administratorId, "Deleted", [], false, cancellationToken);
            }
        }

        if (roleAssignments.Count > 0 || permissionClaims.Count > 0)
        {
            if (!actorPermissions.Contains(RoleManagementPermission))
            {
                throw new UnauthorizedAccessException("Die Berechtigung zur Rollenverwaltung fehlt.");
            }
            RequireOwnedPermissions(
                roles.SelectMany(role => DeserializePermissions(role.Permissions))
                    .Concat(permissionClaims.Select(claim => claim.ClaimValue!)),
                actorPermissions);
        }

        administrator.Status = "Deleted";
        administrator.LockoutEnd = DateTimeOffset.MaxValue;
        administrator.SecurityStamp = Guid.NewGuid().ToString();
        administrator.AccessFailedCount = 0;
        // Die E-Mail-Adresse und der Benutzername werden freigegeben, damit die Adresse später erneut
        // für ein Administrationskonto verwendet werden kann.
        var releasedEmail = $"deleted-{administrator.Id:N}@deleted.invalid";
        administrator.UserName = releasedEmail;
        administrator.NormalizedUserName = releasedEmail.ToUpperInvariant();
        administrator.Email = releasedEmail;
        administrator.NormalizedEmail = releasedEmail.ToUpperInvariant();
        administrator.EmailConfirmed = false;
        db.AdministratorRoleAssignments.RemoveRange(roleAssignments);
        db.UserClaims.RemoveRange(userClaims);
        db.GroupAssignments.RemoveRange(await db.GroupAssignments.Where(item =>
            item.OrganizationId == organizationId && item.AdministratorId == administratorId).ToListAsync(cancellationToken));
        db.CourseLeaderAssignments.RemoveRange(await db.CourseLeaderAssignments.Where(item =>
            item.OrganizationId == organizationId && item.AdministratorId == administratorId).ToListAsync(cancellationToken));
        db.DashboardPreferences.RemoveRange(await db.DashboardPreferences.Where(item =>
            item.OrganizationId == organizationId && item.AdministratorId == administratorId).ToListAsync(cancellationToken));
        db.MemberTablePreferences.RemoveRange(await db.MemberTablePreferences.Where(item =>
            item.OrganizationId == organizationId && item.AdministratorId == administratorId).ToListAsync(cancellationToken));
        db.PasswordResetTokens.RemoveRange(await db.PasswordResetTokens.Where(item =>
            item.OrganizationId == organizationId && item.AccountType == "Administrator" &&
            item.AccountId == administratorId).ToListAsync(cancellationToken));

        var assignedTasks = await db.OrganizationTasks
            .Where(task => task.OrganizationId == organizationId && task.AssigneeIds != "[]")
            .ToListAsync(cancellationToken);
        foreach (var task in assignedTasks)
        {
            try
            {
                var assigneeIds = JsonSerializer.Deserialize<Guid[]>(task.AssigneeIds) ?? [];
                if (assigneeIds.Contains(administratorId))
                {
                    task.AssigneeIds = JsonSerializer.Serialize(assigneeIds.Where(id => id != administratorId));
                }
            }
            catch (JsonException)
            {
                // Unlesbare Zuordnungen werden nicht durch das Löschen eines Kontos verändert.
            }
        }

        AddAudit(organizationId, actorId, "Administrator", administratorId, "AdministratorDeleted");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<RoleResponse>> ListRolesAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var roles = await db.OrganizationRoles.AsNoTracking()
            .Where(role => role.OrganizationId == organizationId)
            .OrderBy(role => role.Name)
            .ToListAsync(cancellationToken);
        return roles.Select(ToResponse).ToArray();
    }

    /// <summary>Erstellt eine Rolle mit Berechtigungen, die der Akteur selbst besitzt.</summary>
    public async Task<RoleResponse> CreateRoleAsync(
        Guid organizationId, Guid actorId, RoleRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(organizationId, actorId, true, cancellationToken);
        ValidateRole(request);
        RequireOwnedPermissions(request.Permissions, actorPermissions);
        if (await db.OrganizationRoles.AnyAsync(role =>
                role.OrganizationId == organizationId &&
                role.Name.ToLower() == request.Name.Trim().ToLower(),
                cancellationToken))
            throw new AdministrationConflictException("A role with this name already exists.");
        var role = new OrganizationRole
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = request.Name.Trim(),
            Permissions = JsonSerializer.Serialize(request.Permissions.Distinct(StringComparer.Ordinal)),
            IsSystemRole = false
        };
        db.OrganizationRoles.Add(role);
        AddRoleAudit(organizationId, actorId, role.RoleId, "RoleCreated", [], request.Permissions);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToResponse(role);
    }

    /// <summary>Übernimmt eine aktuelle, bestätigte Rollenvorschau nach erneuten Sicherheitsprüfungen.</summary>
    public async Task<RoleResponse?> UpdateRoleAsync(
        Guid organizationId,
        Guid actorId,
        Guid roleId,
        RoleRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await LockOrganizationAsync(organizationId, cancellationToken);
        var actorPermissions = await RequireActorAsync(organizationId, actorId, true, cancellationToken);
        ValidateRole(request);
        var role = await db.OrganizationRoles.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.RoleId == roleId,
            cancellationToken);
        if (role is null)
        {
            return null;
        }

        if (role.IsSystemRole)
        {
            throw new AdministrationConflictException("System roles cannot be changed.");
        }
        var oldPermissions = DeserializePermissions(role.Permissions);
        RequireOwnedPermissions(oldPermissions.Concat(request.Permissions), actorPermissions);
        var preview = await BuildRolePreviewAsync(role, actorId, request, cancellationToken);
        if (!IsCurrentPreview(request.PreviewToken, preview.PreviewToken))
            throw new AdministrationConflictException("Die Vorschau ist veraltet. Bitte prüfen und bestätigen Sie die Änderung erneut.");
        await EnsureRoleAdministratorRemainsAsync(organizationId, roleId, request.Permissions,
            null, null, null, null, cancellationToken);
        if (await db.OrganizationRoles.AnyAsync(item =>
                item.OrganizationId == organizationId && item.RoleId != roleId &&
                item.Name.ToLower() == request.Name.Trim().ToLower(),
                cancellationToken))
            throw new AdministrationConflictException("A role with this name already exists.");

        role.Name = request.Name.Trim();
        role.Permissions = JsonSerializer.Serialize(request.Permissions.Distinct(StringComparer.Ordinal));
        AddRoleAudit(organizationId, actorId, roleId, "PermissionChanged", oldPermissions, request.Permissions);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToResponse(role);
    }

    public async Task<IReadOnlyList<GroupResponse>> ListGroupsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var groups = await db.Groups.AsNoTracking()
            .Where(group => group.OrganizationId == organizationId && !group.IsDeleted)
            .OrderByDescending(group => group.IsMainGroup)
            .ThenBy(group => group.Name)
            .ToListAsync(cancellationToken);
        var contributionGroups = await db.ContributionGroups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        return groups.Select(group => ToResponse(group, LinkedGroupContributions(group, contributionGroups)))
            .ToArray();
    }

    public async Task<GroupResponse> CreateGroupAsync(
        Guid organizationId, Guid actorId, GroupRequest request, CancellationToken cancellationToken)
    {
        ValidateGroup(request, creating: true);
        await ValidateParentAsync(organizationId, request.ParentGroupId, null, cancellationToken);
        var selectedIds = request.ContributionGroupIds
                          ?? (request.ContributionGroupId is { } legacyId ? [legacyId] : []);
        var selectedContributions = await ResolveDepartmentContributionGroupsAsync(
            organizationId, selectedIds, cancellationToken);
        if (await db.Groups.AnyAsync(group =>
                group.OrganizationId == organizationId && !group.IsDeleted &&
                group.Name.ToLower() == request.Name!.Trim().ToLower(),
                cancellationToken))
            throw new InvalidOperationException("A group with this name already exists.");
        var group = new Group
        {
            GroupId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = request.Name!.Trim(),
            Description = Normalize(request.Description),
            ParentGroupId = request.ParentGroupId,
            IsActive = request.IsActive ?? true,
            ContributionGroupId = selectedContributions.FirstOrDefault()?.ContributionGroupId,
            ShowInAdmissionForm = request.ShowInAdmissionForm ?? false,
            SportDivisionCode = Normalize(request.SportDivisionCode),
            IsClubAssociationRelevant = request.IsClubAssociationRelevant ?? true
        };
        db.Groups.Add(group);
        foreach (var contribution in selectedContributions)
        {
            if (contribution.GroupId is { } previousGroupId && previousGroupId != group.GroupId)
            {
                foreach (var previousGroup in await db.Groups.Where(item =>
                             item.OrganizationId == organizationId && item.GroupId == previousGroupId &&
                             item.ContributionGroupId == contribution.ContributionGroupId).ToListAsync(cancellationToken))
                    previousGroup.ContributionGroupId = null;
            }
            contribution.GroupId = group.GroupId;
        }
        AddAudit(organizationId, actorId, "Group", group.GroupId, "GroupCreated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(group, selectedContributions);
    }

    /// <summary>Updates a group's details, contribution type and parent within the current organization.</summary>
    public async Task<GroupResponse?> UpdateGroupAsync(
        Guid organizationId,
        Guid actorId,
        Guid groupId,
        GroupRequest request,
        CancellationToken cancellationToken)
    {
        ValidateGroup(request, creating: false);
        var parentGroupId = request.ClearParentGroup ? null : request.ParentGroupId;
        await ValidateParentAsync(organizationId, parentGroupId, groupId, cancellationToken);
        var group = await db.Groups.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.GroupId == groupId && !item.IsDeleted,
            cancellationToken);
        if (group is null)
        {
            return null;
        }

        if (group.IsMainGroup)
        {
            if (request.Name is not null || request.Description is not null ||
                request.ParentGroupId is not null || request.ClearParentGroup || request.IsActive is not null ||
                request.ShowInAdmissionForm == true || Normalize(request.SportDivisionCode) is not null ||
                request.IsClubAssociationRelevant == true)
            {
                throw new InvalidOperationException(
                    "Die Gruppe Hauptverein bildet die Vereinsmitgliedschaft ab und kann nicht geändert werden.");
            }
            if (request.ClearContributionGroup)
            {
                group.ContributionGroupId = null;
            }
            else if (request.ContributionGroupId is { } contributionGroupId)
            {
                await ResolveGroupContributionAsync(
                    organizationId, contributionGroupId, group.ContributionGroupId, forMainGroup: true, cancellationToken);
                group.ContributionGroupId = contributionGroupId;
            }
            AddAudit(organizationId, actorId, "Group", groupId, "GroupUpdated");
            await db.SaveChangesAsync(cancellationToken);
            var allContributionGroups = await db.ContributionGroups.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId)
                .ToListAsync(cancellationToken);
            return ToResponse(group, LinkedGroupContributions(group, allContributionGroups));
        }

        if (request.Name is not null && await db.Groups.AnyAsync(item =>
                item.OrganizationId == organizationId && item.GroupId != groupId &&
                !item.IsDeleted && item.Name.ToLower() == request.Name.Trim().ToLower(),
                cancellationToken))
            throw new InvalidOperationException("A group with this name already exists.");
        if (request.Name is not null) group.Name = request.Name.Trim();
        if (request.Description is not null) group.Description = Normalize(request.Description);
        if (request.ClearParentGroup) group.ParentGroupId = null;
        else if (request.ParentGroupId is not null) group.ParentGroupId = request.ParentGroupId;
        if (request.IsActive is not null) group.IsActive = request.IsActive.Value;
        if (request.ShowInAdmissionForm is not null) group.ShowInAdmissionForm = request.ShowInAdmissionForm.Value;
        if (request.SportDivisionCode is not null) group.SportDivisionCode = Normalize(request.SportDivisionCode);
        if (request.IsClubAssociationRelevant is not null) group.IsClubAssociationRelevant = request.IsClubAssociationRelevant.Value;
        List<Guid>? contributionGroupSelection = request.ContributionGroupIds is not null
            ? request.ContributionGroupIds.ToList()
            : request.ClearContributionGroup
                ? []
                : request.ContributionGroupId is { } legacyContributionGroupId
                    ? [legacyContributionGroupId]
                    : null;
        if (contributionGroupSelection is not null)
        {
            var selectedContributions = await ResolveDepartmentContributionGroupsAsync(
                organizationId, contributionGroupSelection, cancellationToken);
            var selectedIds = selectedContributions.Select(item => item.ContributionGroupId).ToHashSet();
            var allContributionGroups = await db.ContributionGroups
                .Where(item => item.OrganizationId == organizationId)
                .ToListAsync(cancellationToken);
            foreach (var contribution in allContributionGroups)
            {
                if (selectedIds.Contains(contribution.ContributionGroupId))
                {
                    if (contribution.GroupId is { } previousGroupId && previousGroupId != groupId)
                    {
                        foreach (var previousGroup in await db.Groups.Where(item =>
                                     item.OrganizationId == organizationId && item.GroupId == previousGroupId &&
                                     item.ContributionGroupId == contribution.ContributionGroupId)
                                     .ToListAsync(cancellationToken))
                            previousGroup.ContributionGroupId = null;
                    }
                    contribution.GroupId = groupId;
                }
                else if (contribution.GroupId == groupId)
                {
                    contribution.GroupId = null;
                }
            }
            group.ContributionGroupId = selectedContributions.FirstOrDefault()?.ContributionGroupId;
        }
        AddAudit(organizationId, actorId, "Group", groupId, "GroupUpdated");
        await db.SaveChangesAsync(cancellationToken);
        var persistedContributionGroups = await db.ContributionGroups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        return ToResponse(group, LinkedGroupContributions(group, persistedContributionGroups));
    }

    public async Task<GroupAssignmentResponse> AssignGroupAsync(
        Guid organizationId,
        Guid actorId,
        Guid groupId,
        GroupAssignmentRequest request,
        CancellationToken cancellationToken)
    {
        if (request.PersonType is not ("Member" or "Administrator"))
        {
            throw new ArgumentException("PersonType must be Member or Administrator.");
        }

        var group = await db.Groups.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.GroupId == groupId &&
                    item.IsActive && !item.IsDeleted,
            cancellationToken);
        if (group is null)
        {
            throw new KeyNotFoundException("Active group not found.");
        }

        if (group.IsMainGroup)
        {
            throw new InvalidOperationException(
                "Die Zugehörigkeit zum Hauptverein folgt der Mitgliedschaft und kann hier nicht gesetzt werden.");
        }

        var personExists = request.PersonType == "Member"
            ? await db.Members.AnyAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == request.PersonId && !item.IsDeleted,
                cancellationToken)
            : await db.Users.AnyAsync(item =>
                item.OrganizationId == organizationId && item.Id == request.PersonId && item.Status == "Active",
                cancellationToken);
        if (!personExists)
        {
            throw new KeyNotFoundException("Person not found in this organization.");
        }

        if (request.ValidFrom is { } validFrom && request.ValidUntil is { } validUntil && validUntil < validFrom)
        {
            throw new ArgumentException("Das Ende der Gruppenzuordnung darf nicht vor dem Beginn liegen.");
        }

        if (request.PersonType == "Member" &&
            !await MainGroupService.IsWithinMainMembershipAsync(
                db, organizationId, request.PersonId, request.ValidFrom, request.ValidUntil, cancellationToken))
        {
            throw new InvalidOperationException(
                "Eine Gruppenzuordnung setzt eine gültige Zugehörigkeit zum Hauptverein voraus.");
        }

        var existing = await db.GroupAssignments.FirstOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId &&
            (request.PersonType == "Member"
                ? item.MemberId == request.PersonId
                : item.AdministratorId == request.PersonId),
            cancellationToken);
        if (existing is not null)
        {
            if (existing.ValidFrom is not null || existing.ValidUntil is not null)
                throw new InvalidOperationException("Eine zeitlich begrenzte Gruppenzuordnung besteht bereits und muss zuerst geprüft werden.");
            return ToResponse(existing);
        }

        var selectedContributionGroupIds = new List<Guid>();
        if (request.PersonType == "Member")
        {
            if (request.ContributionGroupId is { } requestedContributionGroupId)
                selectedContributionGroupIds.Add(requestedContributionGroupId);
            var mandatoryContributionGroupIds = await db.ContributionGroups.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId &&
                               item.Scope == "Group" && item.IsMandatory &&
                               (item.GroupId == groupId ||
                                item.ContributionGroupId == group.ContributionGroupId))
                .OrderBy(item => item.Name)
                .Select(item => item.ContributionGroupId)
                .ToListAsync(cancellationToken);
            selectedContributionGroupIds.AddRange(mandatoryContributionGroupIds);
            selectedContributionGroupIds = selectedContributionGroupIds.Distinct().ToList();
            foreach (var selectedContributionGroupId in selectedContributionGroupIds)
            {
                await ResolveGroupContributionAsync(
                    organizationId, selectedContributionGroupId, null, group.IsMainGroup, cancellationToken);
            }
        }
        var assignment = new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            GroupId = groupId,
            MemberId = request.PersonType == "Member" ? request.PersonId : null,
            AdministratorId = request.PersonType == "Administrator" ? request.PersonId : null,
            ValidFrom = request.ValidFrom,
            ValidUntil = request.ValidUntil
        };
        db.GroupAssignments.Add(assignment);
        if (assignment.MemberId is { } assignedMemberId)
        {
            var member = await db.Members.SingleAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == assignedMemberId,
                cancellationToken);
            var groupIds = JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? [];
            if (!groupIds.Contains(groupId))
                member.GroupIds = JsonSerializer.Serialize(groupIds.Append(groupId).ToArray());
            var today = await GetLocalTodayAsync(organizationId, cancellationToken);
            foreach (var selectedContributionGroupId in selectedContributionGroupIds)
            {
                await GroupContributionSync.SyncAsync(
                    db, organizationId, assignedMemberId, groupId, selectedContributionGroupId,
                    assignment.ValidFrom ?? today, assignment.ValidUntil, cancellationToken);
            }
        }
        AddAudit(organizationId, actorId, "GroupAssignment", assignment.GroupAssignmentId, "GroupAssignmentCreated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(assignment);
    }

    /// <summary>Setzt das reguläre Ende einer Gruppenzuordnung und erhält ihren Zeitraum für historische Auswertungen.</summary>
    public async Task<GroupAssignmentResponse?> EndGroupAssignmentAsync(
        Guid organizationId,
        Guid actorId,
        Guid groupId,
        Guid assignmentId,
        DateOnly? validUntil,
        CancellationToken cancellationToken)
    {
        if (validUntil is null)
            throw new ArgumentException("Bitte geben Sie ein Enddatum für die Gruppenzuordnung an.");
        var assignment = await db.GroupAssignments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId &&
            item.GroupAssignmentId == assignmentId,
            cancellationToken);
        if (assignment is null) return null;

        if (await db.Groups.AnyAsync(item =>
                item.OrganizationId == organizationId && item.GroupId == groupId &&
                item.IsMainGroup,
                cancellationToken))
        {
            throw new InvalidOperationException(
                "Die Zugehörigkeit zum Hauptverein kann nur durch einen Austritt beendet werden.");
        }
        if (assignment.ValidFrom is { } start && validUntil.Value < start)
            throw new ArgumentException("Das Ende der Gruppenzuordnung darf nicht vor dem Beginn liegen.");
        if (assignment.ValidUntil is not null)
            throw new InvalidOperationException("Die Gruppenzuordnung ist bereits beendet.");

        assignment.ValidUntil = validUntil.Value;
        if (assignment.MemberId is { } memberId)
        {
            await GroupContributionSync.EndForGroupAsync(
                db, organizationId, memberId, groupId, validUntil.Value, removeFuture: false, cancellationToken);
            var member = await db.Members.SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == memberId,
                cancellationToken);
            if (member is not null)
            {
                var groupIds = JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? [];
                member.GroupIds = JsonSerializer.Serialize(groupIds.Where(id => id != groupId).ToArray());
            }
        }
        AddAudit(organizationId, actorId, "GroupAssignment", assignment.GroupAssignmentId, "GroupAssignmentEnded");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(assignment);
    }

    public async Task<bool> RemoveGroupAssignmentAsync(
        Guid organizationId,
        Guid actorId,
        Guid groupId,
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        var assignment = await db.GroupAssignments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId &&
            item.GroupAssignmentId == assignmentId,
            cancellationToken);
        if (assignment is null)
        {
            return false;
        }

        if (await db.Groups.AnyAsync(item =>
                item.OrganizationId == organizationId && item.GroupId == groupId &&
                item.IsMainGroup,
                cancellationToken))
        {
            throw new InvalidOperationException(
                "Die Zugehörigkeit zum Hauptverein kann nur durch einen Austritt beendet werden.");
        }

        db.GroupAssignments.Remove(assignment);
        if (assignment.MemberId is { } memberId &&
            !await db.GroupAssignments.AnyAsync(item =>
                item.OrganizationId == organizationId && item.GroupId == groupId &&
                item.MemberId == memberId && item.GroupAssignmentId != assignmentId,
                cancellationToken))
        {
            await GroupContributionSync.RemoveForGroupAsync(
                db, organizationId, memberId, groupId, cancellationToken);
            var member = await db.Members.SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == memberId,
                cancellationToken);
            if (member is not null)
            {
                var groupIds = JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? [];
                member.GroupIds = JsonSerializer.Serialize(groupIds.Where(id => id != groupId).ToArray());
            }
        }
        AddAudit(organizationId, actorId, "GroupAssignment", assignmentId, "GroupAssignmentRemoved");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<GroupAssignmentResponse>?> ListGroupAssignmentsAsync(
        Guid organizationId, Guid groupId, CancellationToken cancellationToken)
    {
        if (!await db.Groups.AnyAsync(group =>
                group.OrganizationId == organizationId && group.GroupId == groupId && !group.IsDeleted,
                cancellationToken))
            return null;
        var assignments = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.GroupId == groupId)
            .OrderBy(item => item.GroupAssignmentId)
            .ToListAsync(cancellationToken);
        var memberIds = assignments.Where(item => item.MemberId != null).Select(item => item.MemberId!.Value).Distinct().ToList();
        var members = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && memberIds.Contains(item.MemberId))
            .Select(item => new { item.MemberId, item.MemberType, item.FirstName, item.LastName, item.CompanyName, item.MemberNumber })
            .ToListAsync(cancellationToken);
        var administratorIds = assignments.Where(item => item.AdministratorId != null)
            .Select(item => item.AdministratorId!.Value).Distinct().ToList();
        var administrators = await db.Users.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && administratorIds.Contains(item.Id))
            .Select(item => new { item.Id, item.FirstName, item.LastName, item.Email })
            .ToListAsync(cancellationToken);
        return assignments.Select(assignment =>
        {
            string? personName = null;
            string? personDetail = null;
            if (assignment.MemberId is { } memberId)
            {
                var member = members.FirstOrDefault(item => item.MemberId == memberId);
                if (member is not null)
                {
                    personName = member.MemberType == "Company"
                        ? member.CompanyName
                        : string.Join(" ", new[] { member.FirstName, member.LastName }.Where(value => !string.IsNullOrWhiteSpace(value)));
                    if (string.IsNullOrWhiteSpace(personName)) personName = "Unbekanntes Mitglied";
                    personDetail = member.MemberNumber is { } number ? $"Nr. {number}" : null;
                }
            }
            else if (assignment.AdministratorId is { } administratorId)
            {
                var administrator = administrators.FirstOrDefault(item => item.Id == administratorId);
                if (administrator is not null)
                {
                    var fullName = string.Join(" ", new[] { administrator.FirstName, administrator.LastName }
                        .Where(value => !string.IsNullOrWhiteSpace(value)));
                    personName = string.IsNullOrWhiteSpace(fullName) ? administrator.Email : fullName;
                    personDetail = string.IsNullOrWhiteSpace(fullName) ? null : administrator.Email;
                }
            }
            return ToResponse(assignment, personName, personDetail);
        }).ToArray();
    }

    /// <summary>Liefert alle nicht gelöschten Gruppen mit der Anzahl aktuell gültiger Mitgliedszuordnungen.</summary>
    public async Task<IReadOnlyList<MemberGroupSummaryResponse>> ListMemberGroupSummariesAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var today = await GetLocalTodayAsync(organizationId, cancellationToken);
        var groups = await db.Groups.AsNoTracking()
            .Where(group => group.OrganizationId == organizationId && !group.IsDeleted)
            .OrderByDescending(group => group.IsMainGroup)
            .ThenBy(group => group.Name)
            .ToListAsync(cancellationToken);
        var contributionGroups = await db.ContributionGroups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        var assignments = await (
                from assignment in db.GroupAssignments.AsNoTracking()
                join member in db.Members.AsNoTracking()
                    on new { assignment.OrganizationId, MemberId = assignment.MemberId }
                    equals new { member.OrganizationId, MemberId = (Guid?)member.MemberId }
                where assignment.OrganizationId == organizationId && assignment.MemberId != null &&
                      !member.IsDeleted
                select new { assignment.GroupId, assignment.ValidFrom, assignment.ValidUntil })
            .ToListAsync(cancellationToken);
        return groups.Select(group =>
        {
            var linked = LinkedGroupContributions(group, contributionGroups);
            return new MemberGroupSummaryResponse(
                group.GroupId, group.Name, group.Description, group.ParentGroupId, group.IsActive,
                group.IsMainGroup,
                assignments.Count(item => item.GroupId == group.GroupId &&
                                          IsCurrentAssignment(item.ValidFrom, item.ValidUntil, today)),
                linked.FirstOrDefault()?.ContributionGroupId,
                linked.Count == 0 ? null : string.Join(", ", linked.Select(item => item.Name)),
                linked.Select(item => item.ContributionGroupId).ToArray(),
                linked.Select(item => item.Name).ToArray());
        }).ToArray();
    }

    /// <summary>Liefert die Mitgliedszuordnungen einer Gruppe mit Namen, Mitgliedsnummer und Gültigkeitszeitraum.</summary>
    public async Task<IReadOnlyList<GroupMemberResponse>?> ListGroupMembersAsync(
        Guid organizationId, Guid groupId, CancellationToken cancellationToken)
    {
        var groupInfo = await db.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.GroupId == groupId && !item.IsDeleted)
            .Select(item => new { item.IsMainGroup })
            .SingleOrDefaultAsync(cancellationToken);
        if (groupInfo is null) return null;
        var today = await GetLocalTodayAsync(organizationId, cancellationToken);
        var rows = await (
                from assignment in db.GroupAssignments.AsNoTracking()
                join member in db.Members.AsNoTracking()
                    on new { assignment.OrganizationId, MemberId = assignment.MemberId }
                    equals new { member.OrganizationId, MemberId = (Guid?)member.MemberId }
                where assignment.OrganizationId == organizationId && assignment.GroupId == groupId &&
                      assignment.MemberId != null && !member.IsDeleted
                select new
                {
                    assignment.GroupAssignmentId,
                    member.MemberId,
                    member.MemberType,
                    member.FirstName,
                    member.LastName,
                    member.CompanyName,
                    member.MemberNumber,
                    assignment.ValidFrom,
                    assignment.ValidUntil
                })
            .ToListAsync(cancellationToken);
        var rowMemberIds = rows.Select(item => item.MemberId).Distinct().ToList();
        foreach (var memberId in rowMemberIds)
        {
            await GroupContributionSync.DeriveGroupContributionsFromImportAsync(
                db, organizationId, Guid.Empty, memberId, cancellationToken);
        }
        var contributionAssignments = await db.ContributionGroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.GroupId == groupId)
            .OrderByDescending(item => item.ValidFrom)
            .ToListAsync(cancellationToken);
        var contributionGroupNames = await db.ContributionGroups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToDictionaryAsync(item => item.ContributionGroupId, item => item.Name, cancellationToken);
        var response = new List<GroupMemberResponse>();
        foreach (var row in rows)
        {
            var personName = row.MemberType == "Company"
                ? row.CompanyName
                : string.Join(" ", new[] { row.FirstName, row.LastName }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
            if (string.IsNullOrWhiteSpace(personName)) personName = "Unbekanntes Mitglied";
            var contribution = contributionAssignments.FirstOrDefault(item => item.MemberId == row.MemberId);
            response.Add(new GroupMemberResponse(
                row.GroupAssignmentId, row.MemberId, personName!, row.MemberNumber,
                row.ValidFrom, row.ValidUntil,
                IsCurrentAssignment(row.ValidFrom, row.ValidUntil, today),
                contribution?.ContributionGroupId,
                contribution is null ? null : ContributionGroupName(contributionGroupNames, contribution.ContributionGroupId)));
        }
        return response
            .OrderByDescending(item => item.IsCurrent)
            .ThenBy(item => item.PersonName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.MemberNumber)
            .ThenBy(item => item.MemberId)
            .ToArray();
    }

    /// <summary>Leitet die Familiengruppen eines Familienbeitrags zum Stichtag ohne Datenänderung ab.</summary>
    public async Task<FamilyGroupEvaluationResponse?> ListFamilyGroupsAsync(
        Guid organizationId, Guid contributionGroupId, CancellationToken cancellationToken)
    {
        var contributionGroup = await db.ContributionGroups.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionGroupId == contributionGroupId, cancellationToken);
        if (contributionGroup is null) return null;
        if (!contributionGroup.IsFamilyContribution)
            throw new ArgumentException("Die Auswertung ist nur für Familienbeiträge verfügbar.");
        var today = await GetLocalTodayAsync(organizationId, cancellationToken);
        var contributionGroups = await db.ContributionGroups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        var groupsById = contributionGroups.ToDictionary(item => item.ContributionGroupId);
        var validAssignments = await db.ContributionGroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                           item.ValidFrom <= today && (item.ValidUntil == null || item.ValidUntil >= today))
            .ToListAsync(cancellationToken);
        var assignmentsByMember = validAssignments.GroupBy(item => item.MemberId)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.ToList());
        bool IsFamilyAssignment(ContributionGroupAssignment assignment) =>
            groupsById.TryGetValue(assignment.ContributionGroupId, out var item) && item.IsFamilyContribution;
        bool IsPositiveFamilyAssignment(ContributionGroupAssignment assignment) =>
            IsFamilyAssignment(assignment) && groupsById[assignment.ContributionGroupId].AnnualAmount is > 0;
        var familyMemberIds = validAssignments.Where(IsFamilyAssignment)
            .Select(item => item.MemberId).Distinct().ToHashSet();
        var selectedMemberIds = validAssignments
            .Where(item => item.ContributionGroupId == contributionGroupId)
            .Select(item => item.MemberId).ToHashSet();
        var payerAssignmentsByMember = (await db.ContributionPayerAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId)
                .ToListAsync(cancellationToken))
            .GroupBy(item => item.MemberId)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.First());
        var rootCache = new Dictionary<Guid, Guid>();
        Guid ResolveRoot(Guid memberId)
        {
            if (rootCache.TryGetValue(memberId, out var cached)) return cached;
            var visited = new HashSet<Guid>();
            var current = memberId;
            while (visited.Add(current) &&
                   payerAssignmentsByMember.TryGetValue(current, out var assignment) &&
                   assignment.PayerMemberId is { } payerMemberId &&
                   payerMemberId != current)
            {
                current = payerMemberId;
            }
            rootCache[memberId] = current;
            return current;
        }
        var familyMembersByRoot = new Dictionary<Guid, List<Guid>>();
        foreach (var memberId in familyMemberIds)
        {
            var rootId = ResolveRoot(memberId);
            if (!familyMembersByRoot.TryGetValue(rootId, out var memberIds))
            {
                memberIds = [];
                familyMembersByRoot[rootId] = memberIds;
            }
            if (!memberIds.Contains(memberId)) memberIds.Add(memberId);
        }
        var candidateIds = new HashSet<Guid>(familyMemberIds);
        foreach (var rootId in familyMembersByRoot.Keys) candidateIds.Add(rootId);
        foreach (var memberId in selectedMemberIds) candidateIds.Add(memberId);
        var members = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                           candidateIds.Contains(item.MemberId) && !item.IsDeleted)
            .Select(item => new
            {
                item.MemberId, item.MemberType, item.FirstName, item.LastName,
                item.CompanyName, item.MemberNumber, item.BirthDate
            })
            .ToListAsync(cancellationToken);
        var membersById = members.ToDictionary(item => item.MemberId);

        var responseGroups = new List<FamilyGroupResponse>();
        foreach (var (rootId, memberIds) in familyMembersByRoot)
        {
            var activeMemberIds = memberIds.Where(membersById.ContainsKey).Distinct().ToList();
            if (activeMemberIds.Count == 0) continue;
            if (!activeMemberIds.Any(selectedMemberIds.Contains)) continue;
            var rootMember = membersById.TryGetValue(rootId, out var root) ? root : membersById[activeMemberIds[0]];
            var communityMembers = new List<FamilyGroupMemberResponse>();
            var adultCount = 0;
            var personsUpTo18Count = 0;
            var membersWithPositiveFamilyContribution = 0;
            foreach (var memberId in activeMemberIds)
            {
                var member = membersById[memberId];
                var assignments = assignmentsByMember.TryGetValue(memberId, out var currentAssignments)
                    ? currentAssignments : [];
                var labels = assignments
                    .Where(item => groupsById.ContainsKey(item.ContributionGroupId))
                    .Select(item => groupsById[item.ContributionGroupId].Name)
                    .Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                    .ToArray();
                var hasSelectedContribution = assignments.Any(item =>
                    item.ContributionGroupId == contributionGroupId);
                if (assignments.Any(IsPositiveFamilyAssignment)) membersWithPositiveFamilyContribution++;
                var age = AgeAt(member.BirthDate, today);
                if (age is { } completedAge && completedAge <= 18) personsUpTo18Count++;
                else adultCount++;
                communityMembers.Add(new FamilyGroupMemberResponse(
                    memberId, DisplayName(member.MemberType, member.FirstName, member.LastName, member.CompanyName),
                    member.MemberNumber, memberId == rootId ? "Payer" : "Paid", hasSelectedContribution, labels, age));
            }
            var violations = new List<FamilyGroupViolationResponse>();
            if (contributionGroup.MaxAdults is { } maxAdults && adultCount > maxAdults)
                violations.Add(new FamilyGroupViolationResponse("MaxAdults", adultCount, maxAdults));
            if (contributionGroup.MaxPersonsUpTo18 is { } maxPersons && personsUpTo18Count > maxPersons)
                violations.Add(new FamilyGroupViolationResponse("MaxPersonsUpTo18", personsUpTo18Count, maxPersons));
            if (membersWithPositiveFamilyContribution != 1)
                violations.Add(new FamilyGroupViolationResponse("ContributionComposition", membersWithPositiveFamilyContribution, 1));
            if (activeMemberIds.Count == 1 && membersWithPositiveFamilyContribution == 1)
                violations.Add(new FamilyGroupViolationResponse("MissingFamilyMember", activeMemberIds.Count, null));
            responseGroups.Add(new FamilyGroupResponse(
                rootId, DisplayName(rootMember.MemberType, rootMember.FirstName, rootMember.LastName, rootMember.CompanyName),
                rootMember.MemberNumber, adultCount, personsUpTo18Count, violations,
                communityMembers
                    .OrderBy(item => item.MemberId == rootId ? 0 : 1)
                    .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(item => item.MemberNumber)
                    .ThenBy(item => item.MemberId)
                    .ToArray()));
        }
        return new FamilyGroupEvaluationResponse(
            contributionGroup.ContributionGroupId, contributionGroup.Name, contributionGroup.AnnualAmount,
            contributionGroup.Currency, contributionGroup.IsFamilyContribution,
            contributionGroup.MaxAdults, contributionGroup.MaxPersonsUpTo18, today,
            responseGroups
                .OrderBy(item => item.PayerName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.PayerMemberNumber)
                .ThenBy(item => item.PayerMemberId)
                .ToArray());
    }

    /// <summary>Ermittelt den lesbaren Namen eines Mitglieds oder einen Ersatztext.</summary>
    private static string DisplayName(string memberType, string? firstName, string? lastName, string? companyName)
    {
        var name = memberType == "Company"
            ? companyName
            : string.Join(" ", new[] { firstName, lastName }.Where(value => !string.IsNullOrWhiteSpace(value)));
        return string.IsNullOrWhiteSpace(name) ? "Unbekanntes Mitglied" : name;
    }

    /// <summary>Ermittelt das am Stichtag vollendete Alter oder null, wenn kein Geburtsdatum hinterlegt ist.</summary>
    private static int? AgeAt(DateOnly? birthDate, DateOnly cutoffDate)
    {
        if (birthDate is not { } birth) return null;
        var age = cutoffDate.Year - birth.Year;
        if (cutoffDate.Month < birth.Month || (cutoffDate.Month == birth.Month && cutoffDate.Day < birth.Day)) age--;
        return age;
    }

    /// <summary>Entfernt ausschließlich eine Mitgliedszuordnung aus einer Gruppe.</summary>
    public async Task<bool> RemoveMemberGroupAssignmentAsync(
        Guid organizationId, Guid actorId, Guid groupId, Guid assignmentId, CancellationToken cancellationToken)
    {
        var assignment = await db.GroupAssignments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId &&
            item.GroupAssignmentId == assignmentId, cancellationToken);
        if (assignment is null) return false;
        if (assignment.MemberId is null)
            throw new InvalidOperationException("Nur Mitgliedszuordnungen können in der Gruppenübersicht entfernt werden.");
        return await RemoveGroupAssignmentAsync(organizationId, actorId, groupId, assignmentId, cancellationToken);
    }

    /// <summary>Ermittelt das aktuelle Datum in der Zeitzone der Organisation.</summary>
    private Task<DateOnly> GetLocalTodayAsync(Guid organizationId, CancellationToken cancellationToken) =>
        OrganizationClock.GetLocalTodayAsync(db, organizationId, cancellationToken);

    /// <summary>Prüft, ob ein Gültigkeitszeitraum am angegebenen Tag aktiv ist.</summary>
    private static bool IsCurrentAssignment(DateOnly? validFrom, DateOnly? validUntil, DateOnly today) =>
        (validFrom is null || validFrom <= today) && (validUntil is null || validUntil >= today);

    /// <summary>Liest den Namen einer Beitragsgruppe aus der organisationsgebundenen Zuordnung.</summary>
    private static string? ContributionGroupName(
        IReadOnlyDictionary<Guid, string> contributionGroupNames, Guid? contributionGroupId) =>
        contributionGroupId is { } id && contributionGroupNames.TryGetValue(id, out var name) ? name : null;

    /// <summary>Ermittelt alle einer Gruppe zugeordneten Beitragsgruppen einschließlich des bisherigen Standardbeitrags.</summary>
    private static IReadOnlyList<ContributionGroup> LinkedGroupContributions(
        Group group, IReadOnlyCollection<ContributionGroup> contributionGroups)
    {
        var linked = contributionGroups.Where(item => item.GroupId == group.GroupId).ToList();
        if (group.ContributionGroupId is { } legacyId && linked.All(item => item.ContributionGroupId != legacyId))
        {
            var legacy = contributionGroups.FirstOrDefault(item => item.ContributionGroupId == legacyId);
            if (legacy is not null) linked.Add(legacy);
        }
        return linked
            .OrderBy(item => item.ContributionGroupId == group.ContributionGroupId ? 0 : 1)
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Validiert eine Mehrfachauswahl von Gruppenbeiträgen für eine Gruppe oder Abteilung.</summary>
    private async Task<List<ContributionGroup>> ResolveDepartmentContributionGroupsAsync(
        Guid organizationId, IReadOnlyList<Guid> contributionGroupIds, CancellationToken cancellationToken)
    {
        var ids = contributionGroupIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var contributions = await db.ContributionGroups
            .Where(item => item.OrganizationId == organizationId && ids.Contains(item.ContributionGroupId))
            .ToListAsync(cancellationToken);
        if (contributions.Count != ids.Count)
            throw new ArgumentException("Eine gewählte Beitragsgruppe ist nicht verfügbar.");
        if (contributions.Any(item => item.Scope != "Group"))
            throw new ArgumentException("Nur Gruppenbeiträge können einer Gruppe oder Abteilung zugeordnet werden.");
        return ids.Select(id => contributions.Single(item => item.ContributionGroupId == id)).ToList();
    }

    /// <summary>Prüft, ob eine gewählte Beitragsgruppe zur Organisation und zur Art der Gruppe passt.</summary>
    private async Task<ContributionGroup?> ResolveGroupContributionAsync(
        Guid organizationId,
        Guid? contributionGroupId,
        Guid? currentContributionGroupId,
        bool forMainGroup,
        CancellationToken cancellationToken)
    {
        if (contributionGroupId is null) return null;
        var contributionGroup = await db.ContributionGroups.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
                                          item.ContributionGroupId == contributionGroupId.Value,
                cancellationToken);
        if (contributionGroup is null)
        {
            throw new ArgumentException("Die gewählte Beitragsgruppe ist nicht verfügbar.");
        }
        var expectedScope = forMainGroup ? "Main" : "Group";
        if (contributionGroup.Scope != expectedScope)
            throw new ArgumentException(forMainGroup
                ? "Für den Hauptverein sind nur Beiträge für den Hauptverein auswählbar."
                : "Für eine Gruppe oder Abteilung sind nur Gruppenbeiträge auswählbar.");
        return contributionGroup;
    }

    public async Task<IReadOnlyList<CustomFieldResponse>> ListCustomFieldsAsync(
        Guid organizationId,
        string? entityType,
        bool portalOnly,
        CancellationToken cancellationToken)
    {
        var fields = await db.CustomFieldDefinitions.AsNoTracking()
            .Where(field => field.OrganizationId == organizationId && !field.IsDeleted &&
                            (entityType == null || field.EntityType == entityType) &&
                            (!portalOnly || field.IsVisibleInPortal))
            .OrderBy(field => field.SortOrder)
            .ThenBy(field => field.Label)
            .ToListAsync(cancellationToken);
        return fields.Select(ToResponse).ToArray();
    }

    public async Task<CustomFieldResponse> CreateCustomFieldAsync(
        Guid organizationId, Guid actorId, CustomFieldRequest request, CancellationToken cancellationToken)
    {
        ValidateCustomField(request);
        if (await db.CustomFieldDefinitions.AnyAsync(field =>
                field.OrganizationId == organizationId && !field.IsDeleted &&
                field.EntityType == request.EntityType &&
                field.Label.ToLower() == request.Label!.Trim().ToLower(),
                cancellationToken))
            throw new InvalidOperationException("A field with this label already exists for the entity type.");
        var field = new CustomFieldDefinition
        {
            CustomFieldId = Guid.NewGuid(),
            OrganizationId = organizationId,
            EntityType = request.EntityType!,
            Label = request.Label!.Trim(),
            FieldType = request.FieldType!,
            IsRequired = request.IsRequired,
            IsVisibleInPortal = request.IsVisibleInPortal,
            SortOrder = request.SortOrder
        };
        db.CustomFieldDefinitions.Add(field);
        AddAudit(organizationId, actorId, "CustomFieldDefinition", field.CustomFieldId, "CustomFieldChanged");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(field);
    }

    public async Task<CustomFieldResponse?> UpdateCustomFieldAsync(
        Guid organizationId,
        Guid actorId,
        Guid fieldId,
        CustomFieldRequest request,
        CancellationToken cancellationToken)
    {
        ValidateCustomField(request);
        var field = await db.CustomFieldDefinitions.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.CustomFieldId == fieldId && !item.IsDeleted,
            cancellationToken);
        if (field is null)
        {
            return null;
        }

        if (await db.CustomFieldDefinitions.AnyAsync(item =>
                item.OrganizationId == organizationId && item.CustomFieldId != fieldId &&
                !item.IsDeleted && item.EntityType == request.EntityType &&
                item.Label.ToLower() == request.Label!.Trim().ToLower(),
                cancellationToken))
            throw new InvalidOperationException("A field with this label already exists for the entity type.");
        field.EntityType = request.EntityType!;
        field.Label = request.Label!.Trim();
        field.FieldType = request.FieldType!;
        field.IsRequired = request.IsRequired;
        field.IsVisibleInPortal = request.IsVisibleInPortal;
        field.SortOrder = request.SortOrder;
        AddAudit(organizationId, actorId, "CustomFieldDefinition", fieldId, "CustomFieldChanged");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(field);
    }

    public async Task<bool> DeleteCustomFieldAsync(
        Guid organizationId, Guid actorId, Guid fieldId, CancellationToken cancellationToken)
    {
        var field = await db.CustomFieldDefinitions.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.CustomFieldId == fieldId && !item.IsDeleted,
            cancellationToken);
        if (field is null)
        {
            return false;
        }

        if (await db.CustomFieldValues.AnyAsync(
                value => value.OrganizationId == organizationId && value.CustomFieldId == fieldId,
                cancellationToken))
        {
            throw new InvalidOperationException("The field has stored values; migrate or remove those values first.");
        }
        if (field.EntityType == "Member")
        {
            var memberValues = await db.Members.AsNoTracking()
                .Where(member => member.OrganizationId == organizationId)
                .Select(member => member.CustomFieldValues)
                .ToListAsync(cancellationToken);
            if (memberValues.Any(json =>
                    (JsonSerializer.Deserialize<Dictionary<Guid, string?>>(json) ?? [])
                    .ContainsKey(fieldId)))
                throw new InvalidOperationException("The field has stored values; migrate or remove those values first.");
        }

        field.IsDeleted = true;
        AddAudit(organizationId, actorId, "CustomFieldDefinition", fieldId, "CustomFieldDeleted");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<string>> GetDashboardWidgetsAsync(
        Guid organizationId, Guid administratorId, CancellationToken cancellationToken)
    {
        var stored = await db.DashboardPreferences.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.AdministratorId == administratorId)
            .Select(item => item.Widgets)
            .SingleOrDefaultAsync(cancellationToken);
        return stored is null
            ? DefaultWidgets
            : JsonSerializer.Deserialize<string[]>(stored) ?? DefaultWidgets;
    }

    public async Task<IReadOnlyList<string>> SaveDashboardWidgetsAsync(
        Guid organizationId,
        Guid administratorId,
        IReadOnlyList<string> widgets,
        CancellationToken cancellationToken)
    {
        if (widgets.Any(widget => !AvailableWidgets.Contains(widget, StringComparer.Ordinal)) ||
            widgets.Distinct(StringComparer.Ordinal).Count() != widgets.Count)
        {
            throw new ArgumentException("Widgets must be unique supported widget names.");
        }

        var preference = await db.DashboardPreferences.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.AdministratorId == administratorId,
            cancellationToken);
        if (preference is null)
        {
            preference = new DashboardPreference
            {
                OrganizationId = organizationId,
                AdministratorId = administratorId,
                Widgets = "[]"
            };
            db.DashboardPreferences.Add(preference);
        }

        preference.Widgets = JsonSerializer.Serialize(widgets);
        await db.SaveChangesAsync(cancellationToken);
        return widgets;
    }

    /// <summary>Berechnet die freigegebenen Kennzahlen zum selben Vereinsstichtag.</summary>
    public async Task<DashboardResponse> GetDashboardAsync(
        Guid organizationId,
        Guid administratorId,
        bool canReadMembers,
        bool canReadMeetings,
        bool canReadTasks,
        CancellationToken cancellationToken,
        bool canAdmin = false, bool canAudit = false, bool canContacts = false, bool canFinance = false)
    {
        var widgets = await GetDashboardWidgetsAsync(organizationId, administratorId, cancellationToken);
        var zoneId = await db.Organizations.Where(o => o.OrganizationId == organizationId)
            .Select(o => o.TimeZone).SingleAsync(cancellationToken);
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId); }
        catch (TimeZoneNotFoundException) { zone = TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { zone = TimeZoneInfo.Utc; }
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        var today = DateOnly.FromDateTime(now.DateTime);
        var result = new DashboardResponse(widgets, now) { TimeZone = zoneId };
        var ct = cancellationToken;
        if (canReadMembers)
        {
            await result.LoadAsync(["activeMembers", "formerMembers", "entries", "exits", "history"],
                () => LoadMemberMetricsAsync(result, organizationId, today, ct));
            if (canAdmin)
                await result.LoadAsync(["groups"], async () => result.Groups =
                    await CountAssignmentsAsync(organizationId, today, false, ct));
            await result.LoadAsync(["contributions"], async () => result.Contributions =
                await CountAssignmentsAsync(organizationId, today, true, ct));
        }
        if (canReadMeetings)
            await result.LoadAsync(["upcomingEvents"], () => LoadUpcomingEventsAsync(result, organizationId, now, ct));
        if (canReadTasks)
            await result.LoadAsync(["overdueTasks"], () =>
                LoadOverdueTasksAsync(result, organizationId, administratorId, today, ct));
        if (canAdmin || canReadMembers)
            await result.LoadAsync(["attention"], async () =>
            {
                if (canAdmin)
                {
                    result.Invitations = await db.AdministratorInvitations.CountAsync(i =>
                        i.OrganizationId == organizationId && i.AcceptedAt == null && i.ExpiresAt > now, ct);
                    if (canReadMembers)
                        result.Issues = await db.DataQualityIssues.CountAsync(i =>
                            i.OrganizationId == organizationId && !i.IsResolved, ct);
                }
                if (canReadMembers)
                {
                    result.OpenMemberRequests = await LoadOpenMemberRequestsAsync(organizationId, ct);
                    result.OpenAdmissionRequests = await db.AdmissionRequests.CountAsync(request =>
                        request.OrganizationId == organizationId && request.Status == "Open", ct);
                }
            });
        if (canAudit)
            await result.LoadAsync(["changes"], async () => result.Changes =
                await RecentChangesAsync(organizationId, zone, canReadMembers, canAdmin, canReadMeetings,
                    canReadTasks, canContacts, canFinance, ct));
        result.Widgets = widgets.Where(result.Available.Contains).ToArray();
        result.Defaults = DefaultWidgets.Where(result.Available.Contains).ToArray();
        return result;
    }

    public async Task<LoginEntryListResponse> GetLoginEntriesAsync(
        Guid organizationId, AuditLogQuery query, CancellationToken cancellationToken)
    {
        var entries =
            from entry in db.LoginEntries.AsNoTracking()
            join administrator in db.Users.AsNoTracking()
                on new { entry.OrganizationId, entry.AdministratorId }
                equals new { administrator.OrganizationId, AdministratorId = administrator.Id }
            where entry.OrganizationId == organizationId
            select new { entry, administrator };
        if (query.From is { } from) entries = entries.Where(item => item.entry.OccurredAt >= from.ToUniversalTime());
        if (query.To is { } to) entries = entries.Where(item => item.entry.OccurredAt <= to.ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(query.Result))
            entries = entries.Where(item => item.entry.Result == query.Result);
        var count = await entries.CountAsync(cancellationToken);
        var items = await entries.OrderByDescending(item => item.entry.OccurredAt)
            .ThenBy(item => item.entry.LoginEntryId)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(item => new LoginEntryResponse(
                item.entry.LoginEntryId, item.entry.AdministratorId, item.administrator.Email ?? "",
                item.entry.OccurredAt, item.entry.Result, item.entry.IpAddress, item.entry.Device))
            .ToListAsync(cancellationToken);
        return new LoginEntryListResponse(items, count, query.Page, query.PageSize);
    }

    /// <summary>Liest die Anmeldeversuche im Mitgliederbereich der eigenen Organisation nach Zeitraum und Ergebnis.</summary>
    public async Task<MemberLoginEntryListResponse> GetMemberLoginEntriesAsync(
        Guid organizationId, AuditLogQuery query, CancellationToken cancellationToken)
    {
        var entries =
            from entry in db.MemberLoginEntries.AsNoTracking()
            join account in db.MemberAccounts.AsNoTracking()
                on new { entry.OrganizationId, entry.MemberAccountId }
                equals new { account.OrganizationId, account.MemberAccountId }
            where entry.OrganizationId == organizationId
            select new { entry, account };
        if (query.From is { } from) entries = entries.Where(item => item.entry.OccurredAt >= from.ToUniversalTime());
        if (query.To is { } to) entries = entries.Where(item => item.entry.OccurredAt <= to.ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(query.Result))
            entries = entries.Where(item => item.entry.Result == query.Result);
        var count = await entries.CountAsync(cancellationToken);
        var items = await entries.OrderByDescending(item => item.entry.OccurredAt)
            .ThenBy(item => item.entry.MemberLoginEntryId)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(item => new MemberLoginEntryResponse(
                item.entry.MemberLoginEntryId, item.account.MemberId, item.account.Email,
                item.entry.OccurredAt, item.entry.Result, item.entry.IpAddress, item.entry.Device))
            .ToListAsync(cancellationToken);
        return new MemberLoginEntryListResponse(items, count, query.Page, query.PageSize);
    }

    public async Task RecordLoginAsync(
        Administrator administrator,
        string result,
        string? ipAddress,
        string? device,
        CancellationToken cancellationToken)
    {
        db.LoginEntries.Add(new LoginEntry
        {
            LoginEntryId = Guid.NewGuid(),
            OrganizationId = administrator.OrganizationId,
            AdministratorId = administrator.Id,
            OccurredAt = DateTimeOffset.UtcNow,
            Result = result,
            IpAddress = ipAddress,
            Device = device
        });
        if (result == "Succeeded")
        {
            administrator.LastLoginAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordNotificationAsync(
        Guid organizationId, NotificationLogRequest request, CancellationToken cancellationToken)
    {
        var recipientExists =
            await db.Users.AnyAsync(user =>
                user.OrganizationId == organizationId && user.Id == request.RecipientId,
                cancellationToken) ||
            await db.Members.AnyAsync(member =>
                member.OrganizationId == organizationId && member.MemberId == request.RecipientId &&
                !member.IsDeleted,
                cancellationToken);
        if (!recipientExists)
            throw new KeyNotFoundException("The notification recipient is not available in this organization.");
        db.NotificationLogs.Add(new NotificationLog
        {
            NotificationLogId = Guid.NewGuid(),
            OrganizationId = organizationId,
            RecipientId = request.RecipientId,
            Channel = request.Channel,
            Status = request.Status,
            CreatedAt = DateTimeOffset.UtcNow,
            RelatedEntityType = request.RelatedEntityType,
            RelatedEntityId = request.RelatedEntityId
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<NotificationLogListResponse> GetNotificationLogsAsync(
        Guid organizationId, NotificationLogQuery query, CancellationToken cancellationToken)
    {
        var logs = db.NotificationLogs.AsNoTracking()
            .Where(log => log.OrganizationId == organizationId);
        if (!string.IsNullOrWhiteSpace(query.Channel)) logs = logs.Where(log => log.Channel == query.Channel);
        if (!string.IsNullOrWhiteSpace(query.Status)) logs = logs.Where(log => log.Status == query.Status);
        if (query.From is { } from) logs = logs.Where(log => log.CreatedAt >= from.ToUniversalTime());
        if (query.To is { } to) logs = logs.Where(log => log.CreatedAt <= to.ToUniversalTime());
        var count = await logs.CountAsync(cancellationToken);
        var items = await logs.OrderByDescending(log => log.CreatedAt)
            .ThenBy(log => log.NotificationLogId)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(log => new NotificationLogResponse(
                log.NotificationLogId, log.RecipientId, log.Channel, log.Status,
                log.CreatedAt, log.RelatedEntityType, log.RelatedEntityId))
            .ToListAsync(cancellationToken);
        return new NotificationLogListResponse(items, count, query.Page, query.PageSize);
    }

    public static bool IsSupportedPermission(string permission) =>
        AvailablePermissions.Contains(permission, StringComparer.Ordinal);

    private static void ValidateRole(RoleRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100)
            throw new ArgumentException("Role name is required and cannot exceed 100 characters.");
        if (request.Permissions is null || request.Permissions.Count == 0 ||
            request.Permissions.Any(permission => !IsSupportedPermission(permission)) ||
            request.Permissions.Distinct(StringComparer.Ordinal).Count() != request.Permissions.Count)
            throw new ArgumentException("Permissions must be unique supported permission names.");
    }

    private static void ValidateGroup(GroupRequest request, bool creating)
    {
        if (creating && string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("Group name is required.");
        if (request.Name?.Length > 200 || request.Description?.Length > 2000)
            throw new ArgumentException("Group name or description exceeds its maximum length.");
        if (Normalize(request.SportDivisionCode) is { } code && (code.Length > 50 || code.Contains(',') || code.Any(char.IsControl)))
            throw new ArgumentException("Das BLSV-Spartenkennzeichen darf höchstens 50 Zeichen und kein Komma enthalten.");
    }

    private async Task ValidateParentAsync(
        Guid organizationId, Guid? parentGroupId, Guid? groupId, CancellationToken cancellationToken)
    {
        if (parentGroupId is null) return;
        if (parentGroupId == groupId)
            throw new ArgumentException("A group cannot be its own parent.");
        if (!await db.Groups.AnyAsync(group =>
                group.OrganizationId == organizationId && group.GroupId == parentGroupId &&
                group.IsActive && !group.IsDeleted,
                cancellationToken))
            throw new KeyNotFoundException("The parent group is not available in this organization.");
    }

    private static void ValidateCustomField(CustomFieldRequest request)
    {
        if (request.EntityType is not ("Member" or "Contact" or "Event"))
            throw new ArgumentException("EntityType must be a supported record type.");
        if (string.IsNullOrWhiteSpace(request.Label) || request.Label.Trim().Length > 200)
            throw new ArgumentException("Label is required and cannot exceed 200 characters.");
        if (request.FieldType is not ("Text" or "Number" or "Date" or "Boolean" or "Choice"))
            throw new ArgumentException("FieldType is not supported.");
        if (request.SortOrder < 0)
            throw new ArgumentException("SortOrder cannot be negative.");
    }

    private void AddAudit(Guid organizationId, Guid actorId, string entityType, Guid entityId, string action) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = action
        });

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Wandelt ein Konto und seine aktuellen Zuordnungen in die API-Antwort um.</summary>
    private static AdministratorResponse ToResponse(
        Administrator user, IReadOnlyList<Guid> roleIds, IReadOnlyList<Guid> groupIds, bool directRoleManagementPermission) =>
        new(user.Id, user.Email ?? "", user.FirstName, user.LastName, user.Status,
            user.LastLoginAt, roleIds, groupIds, directRoleManagementPermission);

    private static RoleResponse ToResponse(OrganizationRole role) =>
        new(role.RoleId, role.Name, JsonSerializer.Deserialize<string[]>(role.Permissions) ?? [], role.IsSystemRole);

    private static GroupResponse ToResponse(Group group, IReadOnlyList<ContributionGroup>? linkedContributions = null) =>
        new(group.GroupId, group.Name, group.Description, group.ParentGroupId, group.IsActive, group.IsMainGroup,
            linkedContributions?.FirstOrDefault()?.ContributionGroupId ?? group.ContributionGroupId,
            linkedContributions is null || linkedContributions.Count == 0
                ? null
                : string.Join(", ", linkedContributions.Select(item => item.Name)),
            linkedContributions?.Select(item => item.ContributionGroupId).ToArray(),
            linkedContributions?.Select(item => item.Name).ToArray(),
            group.ShowInAdmissionForm,
            group.SportDivisionCode,
            group.IsMainGroup ? null : BlsvSportDivisions.Suggest(group.Name),
            group.IsClubAssociationRelevant);

    private static GroupAssignmentResponse ToResponse(GroupAssignment assignment, string? personName = null, string? personDetail = null) =>
        new(
            assignment.GroupAssignmentId,
            assignment.GroupId,
            assignment.MemberId is null ? "Administrator" : "Member",
            assignment.MemberId ?? assignment.AdministratorId!.Value,
            assignment.ValidFrom,
            assignment.ValidUntil,
            personName,
            personDetail);

    private static CustomFieldResponse ToResponse(CustomFieldDefinition field) =>
        new(field.CustomFieldId, field.EntityType, field.Label, field.FieldType,
            field.IsRequired, field.IsVisibleInPortal, field.SortOrder);
}
