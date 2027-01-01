using System.Security.Claims;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace WeVerein.Api.Tests;

public sealed class AdministrationTests
{
    /// <summary>Verweigert Papierkorb-Aktionen an Mitgliedern ohne Mitgliedsrechte auch bei Leerzeichen im Typ.</summary>
    [Fact]
    public async Task RecycleBinMemberActionsRequireMemberPermissions()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var memberId = Guid.NewGuid();
        db.Members.Add(Member(memberId, organizationId, "Test"));
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);
        Assert.True(await service.TrashAsync(organizationId, actorId, "Member", memberId, true, CancellationToken.None));
        var entry = Assert.Single(await service.ListAsync(organizationId, CancellationToken.None));
        var controller = new RecycleBinController(service, new DenyAuthorizationService())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = Principal(organizationId, actorId) }
            }
        };
        Assert.IsType<ForbidResult>((await controller.Restore(" Member ", memberId, CancellationToken.None)).Result);
        Assert.IsType<ForbidResult>(await controller.PermanentlyDelete(entry.RecycleBinEntryId, new PermanentDeleteRequest(true), CancellationToken.None));
        Assert.IsType<ForbidResult>((await controller.TrashMembers(
            new BulkMemberDeleteRequest([memberId], true),
            CancellationToken.None)).Result);
        Assert.True(db.Members.Single().IsDeleted);
    }

    /// <summary>Verweigert Berechtigungen für den isolierten Controller-Test.</summary>
    private sealed class DenyAuthorizationService : IAuthorizationService
    {
        /// <summary>Verweigert die Prüfung einzelner Anforderungen.</summary>
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            Task.FromResult(AuthorizationResult.Failed());

        /// <summary>Verweigert die Prüfung benannter Richtlinien.</summary>
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(AuthorizationResult.Failed());
    }

    /// <summary>Prüft, dass ein entzogener direkter Anspruch trotz bestehender Sitzung sofort unwirksam ist.</summary>
    [Fact]
    public async Task RemovedDirectPermissionIsNotAcceptedFromExistingSession()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        db.UserClaims.Add(new IdentityUserClaim<Guid>
        {
            UserId = administratorId,
            ClaimType = "permission",
            ClaimValue = "finance.read"
        });
        await db.SaveChangesAsync();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
            new Claim("organization_id", organizationId.ToString()),
            new Claim("permission", "finance.read")
        ], "test"));

        Assert.True(await AuthorizeAsync(db, principal, "finance.read"));
        db.UserClaims.Remove(db.UserClaims.Single());
        await db.SaveChangesAsync();
        Assert.False(await AuthorizeAsync(db, principal, "finance.read"));
    }

    /// <summary>Prüft Vorschau, Konflikt bei neuer Einladung und das Berechtigungsprotokoll.</summary>
    [Fact]
    public async Task RolePreviewDetectsChangedAssignmentsAndAuditsConfirmedPermissions()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write",
            "roles.manage", "members.read", "members.write");
        var service = CreateAdministrationService(db);
        var role = await service.CreateRoleAsync(
            organizationId, actorId, new RoleRequest("Mitglieder", ["members.read"]), CancellationToken.None);
        var request = new RoleRequest("Mitglieder", ["members.write"]);
        var preview = await service.PreviewRoleAsync(organizationId, actorId, role.RoleId, request, CancellationToken.None);
        Assert.Equal(["members.write"], preview!.AddedPermissions);
        Assert.Equal(["members.read"], preview.RemovedPermissions);
        Assert.Empty(preview.Invitations);
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateRoleAsync(
            organizationId, actorId, role.RoleId, request with { PreviewToken = "unprotected-preview" }, CancellationToken.None));
        var invitation = await service.InviteAdministratorAsync(organizationId, actorId,
            new AdministratorInvitationRequest { Email = "invite@example.invalid", RoleIds = [role.RoleId] },
            CancellationToken.None);
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateRoleAsync(
            organizationId, actorId, role.RoleId, request with { PreviewToken = preview.PreviewToken }, CancellationToken.None));
        Assert.Equal(["members.read"], (await service.ListRolesAsync(organizationId, CancellationToken.None)).Single().Permissions);
        Assert.True(await service.RevokeInvitationAsync(
            organizationId, actorId, invitation.AdministratorInvitationId, CancellationToken.None));
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateRoleAsync(
            organizationId, actorId, role.RoleId, request with { PreviewToken = preview.PreviewToken }, CancellationToken.None));
        await service.InviteAdministratorAsync(organizationId, actorId,
            new AdministratorInvitationRequest { Email = "invite@example.invalid", RoleIds = [role.RoleId] },
            CancellationToken.None);
        var refreshed = await service.PreviewRoleAsync(organizationId, actorId, role.RoleId, request, CancellationToken.None);
        Assert.Equal("invite@example.invalid", Assert.Single(refreshed!.Invitations).Email);
        await service.UpdateRoleAsync(organizationId, actorId, role.RoleId,
            request with { PreviewToken = refreshed.PreviewToken }, CancellationToken.None);
        var audit = Assert.Single(db.AuditEntries.Where(entry => entry.Action == "PermissionChanged"));
        Assert.Equal(actorId, audit.AdministratorId);
        Assert.Contains("members.read", audit.ChangeSummary);
        Assert.Contains("members.write", audit.ChangeSummary);
    }

    /// <summary>Prüft Löschsperre, Zurückziehen einer Einladung und Ungültigkeit des Tokens.</summary>
    [Fact]
    public async Task RoleDeletionWaitsForInvitationRevocationAndRequiresConfirmation()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write", "roles.manage", "members.read");
        var service = CreateAdministrationService(db);
        var role = await service.CreateRoleAsync(
            organizationId, actorId, new RoleRequest("Lesen", ["members.read"]), CancellationToken.None);
        var invitation = await service.InviteAdministratorAsync(organizationId, actorId,
            new AdministratorInvitationRequest { Email = "invite@example.invalid", RoleIds = [role.RoleId] },
            CancellationToken.None);
        await Assert.ThrowsAsync<AdministrationConflictException>(() =>
            service.DeleteRoleAsync(organizationId, actorId, role.RoleId, false, CancellationToken.None));
        await Assert.ThrowsAsync<AdministrationConflictException>(() =>
            service.DeleteRoleAsync(organizationId, actorId, role.RoleId, true, CancellationToken.None));
        Assert.True(await service.RevokeInvitationAsync(
            organizationId, actorId, invitation.AdministratorInvitationId, CancellationToken.None));
        Assert.False(await service.AcceptAdministratorInvitationAsync(
            new AdministratorInvitationAcceptanceRequest { Token = invitation.InvitationToken, Password = "Strong!Password123" },
            CancellationToken.None));
        Assert.True(await service.DeleteRoleAsync(organizationId, actorId, role.RoleId, true, CancellationToken.None));
        Assert.Contains(db.AuditEntries, entry => entry.Action == "RoleDeleted" && entry.ChangeSummary.Contains("members.read"));
    }

    /// <summary>Prüft, dass Rechte jenseits der eigenen Berechtigungen weder vergeben noch bearbeitet werden können.</summary>
    [Fact]
    public async Task RoleManagementRejectsPrivilegesBeyondTheActor()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write", "roles.manage", "members.read");
        var role = new OrganizationRole
        {
            RoleId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Finanzen",
            Permissions = JsonSerializer.Serialize(new[] { "finance.write" })
        };
        db.OrganizationRoles.Add(role);
        var targetId = Guid.NewGuid();
        db.Users.Add(Administrator(organizationId, targetId, "target@example.invalid"));
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId, AdministratorId = targetId, RoleId = role.RoleId
        });
        var invitationId = Guid.NewGuid();
        db.AdministratorInvitations.Add(new AdministratorInvitation
        {
            AdministratorInvitationId = invitationId, OrganizationId = organizationId, InvitedBy = actorId,
            Email = "higher@example.invalid", TokenHash = "test", RoleIds = JsonSerializer.Serialize(new[] { role.RoleId }),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
        });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateRoleAsync(
            organizationId, actorId, new RoleRequest("Finanzen neu", ["finance.write"]), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.PreviewRoleAsync(
            organizationId, actorId, role.RoleId, new RoleRequest("Finanzen", ["members.read"]), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.InviteAdministratorAsync(
            organizationId, actorId, new AdministratorInvitationRequest { Email = "invite@example.invalid", RoleIds = [role.RoleId] },
            CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeleteRoleAsync(
            organizationId, actorId, role.RoleId, true, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateAdministratorAsync(
            organizationId, actorId, targetId, new AdministratorUpdateRequest { RoleIds = [] }, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RevokeInvitationAsync(
            organizationId, actorId, invitationId, CancellationToken.None));
    }

    /// <summary>Prüft die Unveränderlichkeit von Systemrollen und den Schutz zugeordneter Rollen.</summary>
    [Fact]
    public async Task SystemAndAssignedRolesCannotBeDeleted()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write", "roles.manage", "members.read");
        var systemRole = new OrganizationRole
        {
            RoleId = Guid.NewGuid(), OrganizationId = organizationId, Name = "System",
            Permissions = JsonSerializer.Serialize(new[] { "members.read" }), IsSystemRole = true
        };
        var assignedRole = new OrganizationRole
        {
            RoleId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Zugeordnet",
            Permissions = JsonSerializer.Serialize(new[] { "members.read" })
        };
        db.OrganizationRoles.AddRange(systemRole, assignedRole);
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId, AdministratorId = actorId, RoleId = assignedRole.RoleId
        });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.PreviewRoleAsync(
            organizationId, actorId, systemRole.RoleId, new RoleRequest("System", ["members.read"]), CancellationToken.None));
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.DeleteRoleAsync(
            organizationId, actorId, systemRole.RoleId, true, CancellationToken.None));
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.DeleteRoleAsync(
            organizationId, actorId, assignedRole.RoleId, true, CancellationToken.None));
    }

    /// <summary>Prüft, dass nur gültige, nicht angenommene Einladungen die Rollenlöschung blockieren.</summary>
    [Fact]
    public async Task ExpiredInvitationDoesNotBlockRoleDeletion()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write", "roles.manage", "members.read");
        var service = CreateAdministrationService(db);
        var role = await service.CreateRoleAsync(
            organizationId, actorId, new RoleRequest("Lesen", ["members.read"]), CancellationToken.None);
        var invitation = await service.InviteAdministratorAsync(organizationId, actorId,
            new AdministratorInvitationRequest { Email = "expired@example.invalid", RoleIds = [role.RoleId] },
            CancellationToken.None);
        db.AdministratorInvitations.Single(item => item.AdministratorInvitationId == invitation.AdministratorInvitationId)
            .ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        Assert.True(await service.DeleteRoleAsync(organizationId, actorId, role.RoleId, true, CancellationToken.None));
    }

    /// <summary>Prüft den Aussperrschutz für direkte Rechte, Kontostatus, Rollenzuordnung und Rollenänderung.</summary>
    [Fact]
    public async Task LastCapableRoleAdministratorCannotLoseAccess()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write", "roles.manage");
        var service = CreateAdministrationService(db);
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateAdministratorAsync(
            organizationId, actorId, actorId, new AdministratorUpdateRequest { Status = "Inactive" }, CancellationToken.None));
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateAdministratorAsync(
            organizationId, actorId, actorId, new AdministratorUpdateRequest { HasDirectRoleManagementPermission = false },
            CancellationToken.None));

        var role = await service.CreateRoleAsync(organizationId, actorId,
            new RoleRequest("Rollenverwaltung", ["roles.manage"]), CancellationToken.None);
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId, AdministratorId = actorId, RoleId = role.RoleId
        });
        await db.SaveChangesAsync();
        await service.UpdateAdministratorAsync(organizationId, actorId, actorId,
            new AdministratorUpdateRequest { HasDirectRoleManagementPermission = false }, CancellationToken.None);
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateAdministratorAsync(
            organizationId, actorId, actorId, new AdministratorUpdateRequest { RoleIds = [] }, CancellationToken.None));
        var request = new RoleRequest("Rollenverwaltung", ["administration.read"]);
        var preview = await service.PreviewRoleAsync(organizationId, actorId, role.RoleId, request, CancellationToken.None);
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateRoleAsync(
            organizationId, actorId, role.RoleId, request with { PreviewToken = preview!.PreviewToken }, CancellationToken.None));
        Assert.Equal("Active", db.Users.Single().Status);
        Assert.Single(db.AdministratorRoleAssignments);
    }

    [Fact]
    public async Task RolePermissionsAreEvaluatedFromCurrentOrganizationRoleOnEveryRequest()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, administratorId,
            "administration.read", "administration.write", "roles.manage", "finance.read", "members.read");
        var role = new OrganizationRole
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = "Finance",
            Permissions = JsonSerializer.Serialize(new[] { "finance.read" })
        };
        db.OrganizationRoles.Add(role);
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            RoleId = role.RoleId
        });
        await db.SaveChangesAsync();
        var principal = Principal(organizationId, administratorId);

        Assert.True(await AuthorizeAsync(db, principal, "finance.read"));

        var service = CreateAdministrationService(db);
        var request = new RoleRequest("Finance", ["members.read"]);
        var preview = await service.PreviewRoleAsync(organizationId, administratorId, role.RoleId, request, CancellationToken.None);
        db.UserClaims.Remove(db.UserClaims.Single(claim => claim.ClaimValue == "roles.manage"));
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateRoleAsync(
            organizationId, administratorId, role.RoleId,
            request with { PreviewToken = preview!.PreviewToken }, CancellationToken.None));
        await GrantPermissionsAsync(db, administratorId, "roles.manage");
        await service.UpdateRoleAsync(
            organizationId,
            administratorId,
            role.RoleId,
            request with { PreviewToken = preview!.PreviewToken },
            CancellationToken.None);

        db.UserClaims.Remove(db.UserClaims.Single(claim => claim.ClaimValue == "finance.read"));
        await db.SaveChangesAsync();
        Assert.False(await AuthorizeAsync(db, principal, "finance.read"));
        Assert.True(await AuthorizeAsync(db, principal, "members.read"));
        Assert.Contains(db.AuditEntries, entry => entry.Action == "PermissionChanged");
        db.Users.Single().Status = "Inactive";
        await db.SaveChangesAsync();
        Assert.False(await AuthorizeAsync(db, principal, "members.read"));
    }

    [Fact]
    public async Task OrganizationUpdateRejectsDuplicateAbbreviationAndTrimsName()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        db.Organizations.AddRange(
            Organization(Guid.NewGuid(), "Zweiter Verein", "ZV"));
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOrganizationAsync(
            organizationId, actorId,
            new OrganizationUpdateRequest { Abbreviation = "zv" }, CancellationToken.None));

        var updated = await service.UpdateOrganizationAsync(
            organizationId, actorId,
            new OrganizationUpdateRequest { Name = "  Neuer Name  ", TimeZone = "Europe/Berlin" },
            CancellationToken.None);
        Assert.Equal("Neuer Name", updated!.Name);
        Assert.Equal("Europe/Berlin", updated.TimeZone);
        Assert.Equal(JsonValueKind.Object, updated.Settings.ValueKind);
        Assert.Contains(db.AuditEntries, entry => entry.Action == "OrganizationUpdated");
    }

    /// <summary>Verhindert das Ausschalten der Organisationsmitglieder-Freigabe, solange Organisationsmitglieder vorhanden sind.</summary>
    [Fact]
    public async Task OrganizationCannotDisableOrganizationMembersWhileCompanyExists()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var organization = await db.Organizations.SingleAsync(item => item.OrganizationId == organizationId);
        organization.Settings = """{"allowOrganizationMembers":true}""";
        db.Members.Add(new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Company",
            CompanyName = "Firma", Status = "Active"
        });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOrganizationAsync(
            organizationId, actorId,
            new OrganizationUpdateRequest
            {
                Settings = JsonDocument.Parse("""{"allowOrganizationMembers":false}""").RootElement.Clone()
            }, CancellationToken.None));

        Assert.Contains("Organisationen", exception.Message);
        Assert.Equal("""{"allowOrganizationMembers":true}""", organization.Settings);
    }

    /// <summary>Erlaubt das Ausschalten der Organisationsmitglieder-Freigabe, wenn keine Organisationsmitglieder vorhanden sind.</summary>
    [Fact]
    public async Task OrganizationCanDisableOrganizationMembersWithoutCompany()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var organization = await db.Organizations.SingleAsync(item => item.OrganizationId == organizationId);
        organization.Settings = """{"allowOrganizationMembers":true}""";
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        var updated = await service.UpdateOrganizationAsync(
            organizationId, actorId,
            new OrganizationUpdateRequest { Settings = JsonDocument.Parse("{}").RootElement.Clone() },
            CancellationToken.None);

        Assert.False(updated!.Settings.TryGetProperty("allowOrganizationMembers", out _));
    }

    [Fact]
    public async Task GroupAssignmentRejectsInactiveAndForeignOrganizationMembers()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var otherOrganizationId = Guid.NewGuid();
        db.Organizations.Add(Organization(otherOrganizationId, "Anderer Verein"));
        var memberId = Guid.NewGuid();
        db.Members.Add(Member(memberId, otherOrganizationId, "Fremdes Mitglied"));
        var groupId = Guid.NewGuid();
        db.Groups.Add(new Group
        {
            GroupId = groupId,
            OrganizationId = organizationId,
            Name = "Vorstand",
            IsActive = false
        });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.AssignGroupAsync(
            organizationId, administratorId, groupId,
            new GroupAssignmentRequest("Member", memberId), CancellationToken.None));

        db.Groups.Single(item => item.GroupId == groupId).IsActive = true;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.AssignGroupAsync(
            organizationId, administratorId, groupId,
            new GroupAssignmentRequest("Member", memberId), CancellationToken.None));
    }

    /// <summary>Verifies that an administrator can remove an existing parent from a group.</summary>
    [Fact]
    public async Task GroupParentCanBeCleared()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        db.Groups.AddRange(
            new Group { GroupId = parentId, OrganizationId = organizationId, Name = "Hauptgruppe" },
            new Group
            {
                GroupId = childId,
                OrganizationId = organizationId,
                Name = "Untergruppe",
                ParentGroupId = parentId
            });
        await db.SaveChangesAsync();

        var updated = await CreateAdministrationService(db).UpdateGroupAsync(
            organizationId,
            administratorId,
            childId,
            new GroupRequest { ClearParentGroup = true },
            CancellationToken.None);

        Assert.Null(updated!.ParentGroupId);
        Assert.Null(db.Groups.Single(group => group.GroupId == childId).ParentGroupId);
    }

    /// <summary>Verifies that group assignments are removable, audited, and independent of the member account.</summary>
    [Fact]
    public async Task GroupAssignmentsCanBeRemovedWithoutDeletingPersonAndAreAudited()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var memberId = Guid.NewGuid();
        var firstGroupId = Guid.NewGuid();
        var secondGroupId = Guid.NewGuid();
        db.Members.Add(Member(memberId, organizationId, "Gruppenmitglied", entryDate: new DateOnly(2020, 1, 1)));
        db.Groups.AddRange(
            new Group { GroupId = firstGroupId, OrganizationId = organizationId, Name = "Erste Gruppe" },
            new Group { GroupId = secondGroupId, OrganizationId = organizationId, Name = "Zweite Gruppe" });
        await db.SaveChangesAsync();
        await MainGroupService.SynchronizeAsync(
            db, organizationId, memberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        var firstAssignment = await service.AssignGroupAsync(
            organizationId, administratorId, firstGroupId,
            new GroupAssignmentRequest("Member", memberId), CancellationToken.None);
        await service.AssignGroupAsync(
            organizationId, administratorId, secondGroupId,
            new GroupAssignmentRequest("Member", memberId), CancellationToken.None);
        Assert.True(await service.RemoveGroupAssignmentAsync(
            organizationId, administratorId, firstGroupId,
            firstAssignment.GroupAssignmentId, CancellationToken.None));

        var member = Assert.Single(db.Members, item => item.MemberId == memberId);
        Assert.Equal([secondGroupId], JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? []);
        Assert.Single(db.GroupAssignments, assignment => assignment.GroupId == secondGroupId);
        Assert.Contains(db.AuditEntries, entry => entry.Action == "GroupAssignmentCreated");
        Assert.Contains(db.AuditEntries, entry => entry.Action == "GroupAssignmentRemoved");
    }

    /// <summary>Verifies required group names, stored descriptions, and self-parent validation.</summary>
    [Fact]
    public async Task GroupRequiresNameStoresDescriptionAndRejectsSelfParent()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var service = CreateAdministrationService(db);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(
            organizationId, administratorId, new GroupRequest { Name = " " }, CancellationToken.None));

        var group = await service.CreateGroupAsync(
            organizationId, administratorId,
            new GroupRequest { Name = "Vorstand", Description = "Gewählte Vereinsleitung" },
            CancellationToken.None);
        Assert.Equal("Gewählte Vereinsleitung", group.Description);
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateGroupAsync(
            organizationId, administratorId, group.GroupId,
            new GroupRequest { ParentGroupId = group.GroupId }, CancellationToken.None));
    }

    /// <summary>Prüft, dass eine Gruppe für das Online-Aufnahmeformular freigegeben und wieder ausgeblendet werden kann.</summary>
    [Fact]
    public async Task GroupCanBeExposedForAdmissionForm()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var service = CreateAdministrationService(db);

        var created = await service.CreateGroupAsync(
            organizationId, administratorId,
            new GroupRequest { Name = "Fußball", ShowInAdmissionForm = true },
            CancellationToken.None);

        Assert.True(created.ShowInAdmissionForm);
        Assert.True(db.Groups.Single(item => item.GroupId == created.GroupId).ShowInAdmissionForm);
        var listed = (await service.ListGroupsAsync(organizationId, CancellationToken.None))
            .Single(item => item.GroupId == created.GroupId);
        Assert.True(listed.ShowInAdmissionForm);

        var updated = await service.UpdateGroupAsync(
            organizationId, administratorId, created.GroupId,
            new GroupRequest { ShowInAdmissionForm = false },
            CancellationToken.None);
        Assert.False(updated!.ShowInAdmissionForm);
        Assert.False(db.Groups.Single(item => item.GroupId == created.GroupId).ShowInAdmissionForm);
    }

    /// <summary>Verifies deactivation audit logging and immediate loss of protected access.</summary>
    [Fact]
    public async Task AdministratorDeactivationIsAuditedAndRevokesAuthorization()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, administratorId, "administration.read", "administration.write", "roles.manage");
        var backupId = Guid.NewGuid();
        db.Users.Add(Administrator(organizationId, backupId, "backup@example.invalid"));
        await db.SaveChangesAsync();
        await GrantPermissionsAsync(db, backupId, "administration.read", "administration.write", "roles.manage");
        var role = new OrganizationRole
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = "Administration lesen",
            Permissions = JsonSerializer.Serialize(new[] { "administration.read" })
        };
        db.OrganizationRoles.Add(role);
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            RoleId = role.RoleId
        });
        await db.SaveChangesAsync();
        var principal = Principal(organizationId, administratorId);

        Assert.True(await AuthorizeAsync(db, principal, "administration.read"));
        var updated = await CreateAdministrationService(db).UpdateAdministratorAsync(
            organizationId, administratorId, administratorId,
            new AdministratorUpdateRequest { Status = "Inactive" }, CancellationToken.None);

        Assert.Equal("Inactive", updated!.Status);
        Assert.False(await AuthorizeAsync(db, principal, "administration.read"));
        Assert.Contains(db.AuditEntries, entry => entry.Action == "AdministratorUpdated");
    }

    /// <summary>Verifies field-type validation and protects stored values from field deletion.</summary>
    [Fact]
    public async Task CustomFieldTypeIsValidatedAndStoredValuesBlockDeletion()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var service = CreateAdministrationService(db);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCustomFieldAsync(
            organizationId, administratorId,
            new CustomFieldRequest
            {
                EntityType = "Member",
                Label = "Mitgliedsnummer",
                FieldType = "Unsupported"
            },
            CancellationToken.None));

        var fieldId = Guid.NewGuid();
        var member = Member(Guid.NewGuid(), organizationId, "Gruppenmitglied");
        member.CustomFieldValues = JsonSerializer.Serialize(
            new Dictionary<Guid, string?> { [fieldId] = "42" });
        db.CustomFieldDefinitions.Add(new CustomFieldDefinition
        {
            CustomFieldId = fieldId,
            OrganizationId = organizationId,
            EntityType = "Member",
            Label = "Mitgliedsnummer",
            FieldType = "Number"
        });
        db.Members.Add(member);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteCustomFieldAsync(
            organizationId, administratorId, fieldId, CancellationToken.None));
        Assert.Single(await service.ListCustomFieldsAsync(
            organizationId, "Member", false, CancellationToken.None));
    }

    /// <summary>Prüft Pflichtfeldregeln für individuelle Mitgliedsfelder vor dem Speichern.</summary>
    [Fact]
    public async Task RequiredCustomMemberFieldIsValidatedBeforePersistence()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var fieldId = Guid.NewGuid();
        db.CustomFieldDefinitions.Add(new CustomFieldDefinition
        {
            CustomFieldId = fieldId,
            OrganizationId = organizationId,
            EntityType = "Member",
            Label = "Mitgliedsnummer",
            FieldType = "Number",
            IsRequired = true,
            IsVisibleInPortal = true
        });
        await db.SaveChangesAsync();
        var controller = CreateMemberProfilesController(db, organizationId, administratorId);

        var invalid = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = new MemberAddressRequest { Street = "1 Main Street", City = "London", PostalCode = "SW1A 1AA" },
                Status = "Active"
            },
            CancellationToken.None);

        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value);
        Assert.Empty(await db.Members.ToListAsync());

        var valid = await CreateMemberProfilesController(db, organizationId, administratorId).CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = new MemberAddressRequest { Street = "1 Main Street", City = "London", PostalCode = "SW1A 1AA" },
                Status = "Active",
                CustomFieldValues = new Dictionary<Guid, string?> { [fieldId] = "42" }
            },
            CancellationToken.None);
        Assert.Equal("42", Assert.IsType<CreatedAtActionResult>(valid.Result)
            .Value is MemberProfileResponse response ? response.CustomFieldValues[fieldId] : null);
    }

    /// <summary>Prüft Zeitreihe, Gruppenzuordnungen, Protokollvorschau und Rechte am Dashboard.</summary>
    [Fact]
    public async Task DashboardBuildsHistoryAssignmentsAndRecentChanges()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var memberId = Guid.NewGuid();
        db.Members.AddRange(
            new Member
            {
                MemberId = memberId, OrganizationId = organizationId, MemberType = "Person",
                FirstName = "Anna", LastName = "Test", Status = "Active",
                EntryDate = new DateOnly(today.Year, today.Month, 1)
            },
            new Member
            {
                MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person",
                FirstName = "Alt", LastName = "Test", Status = "Former",
                EntryDate = today.AddYears(-2), ExitDate = new DateOnly(today.Year, today.Month, 1)
            });
        var groupId = Guid.NewGuid();
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Fußball" });
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId,
            MemberId = memberId, ValidFrom = today.AddDays(-1)
        });
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = administratorId,
            Action = "MemberCreated", EntityType = "Member", EntityId = memberId,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = "secret old value"
        });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        var dashboard = await service.GetDashboardAsync(
            organizationId, administratorId, true, false, false, CancellationToken.None,
            canAdmin: true, canAudit: true, canContacts: false, canFinance: false);

        Assert.Equal(1, dashboard.ActiveMembers);
        Assert.Equal(1, dashboard.Entries);
        Assert.Equal(1, dashboard.Exits);
        Assert.Equal(12, dashboard.History!.Length);
        Assert.Equal(1, Assert.Single(dashboard.Groups!).Value);
        Assert.Equal("Fußball", dashboard.Groups![0].Name);
        Assert.Contains("Mitglied", Assert.Single(dashboard.Changes!).Label);
        Assert.DoesNotContain("secret old value", dashboard.Changes![0].Label);

        var restricted = await service.GetDashboardAsync(
            organizationId, administratorId, true, false, false, CancellationToken.None);
        Assert.Null(restricted.Groups);
        Assert.Null(restricted.Changes);
        Assert.Equal(1, restricted.Entries);
    }

    [Fact]
    public async Task DashboardPreferencesPersistAndMetricsRespectReadPermissions()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        db.Members.AddRange(
            Member(Guid.NewGuid(), organizationId, "Active member", "Active"),
            Member(Guid.NewGuid(), organizationId, "Former member", "Former"));
        var restrictedGroupId = Guid.NewGuid();
        db.Groups.Add(new Group { GroupId = restrictedGroupId, OrganizationId = organizationId, Name = "Vorstand" });
        db.OrganizationTasks.AddRange(
            new OrganizationTask
            {
                TaskId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Title = "Overdue task",
                DueAt = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)),
                Status = "Open"
            },
            new OrganizationTask
            {
                TaskId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Title = "Restricted overdue task",
                DueAt = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)),
                Status = "Open",
                GroupId = restrictedGroupId
            });
        db.Events.Add(new Event
        {
            EventId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Title = "Upcoming event",
            StartsAt = DateTimeOffset.UtcNow.AddDays(1),
            EndsAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(1)
        });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);
        await service.SaveDashboardWidgetsAsync(
            organizationId, administratorId, ["activeMembers", "overdueTasks"], CancellationToken.None);

        var storedWidgets = await service.GetDashboardWidgetsAsync(
            organizationId, administratorId, CancellationToken.None);
        var dashboard = await service.GetDashboardAsync(
            organizationId, administratorId, true, false, true, CancellationToken.None);

        Assert.Equal(["activeMembers", "overdueTasks"], storedWidgets);
        Assert.Equal(1, dashboard.ActiveMembers);
        Assert.Equal(1, dashboard.FormerMembers);
        Assert.Null(dashboard.UpcomingEvents);
        Assert.Null(dashboard.UpcomingEventList);
        Assert.Equal(1, dashboard.OverdueTasks);
        var overdueItem = Assert.Single(dashboard.OverdueTaskList!);
        Assert.Equal("Overdue task", overdueItem.Title);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)), overdueItem.DueAt);

        var fullDashboard = await service.GetDashboardAsync(
            organizationId, administratorId, true, true, true, CancellationToken.None);
        Assert.Equal(1, fullDashboard.UpcomingEvents);
        var upcomingItem = Assert.Single(fullDashboard.UpcomingEventList!);
        Assert.Equal("Upcoming event", upcomingItem.Title);

        db.Members.Single(item => item.Status == "Former").Status = "Active";
        db.OrganizationTasks.Single(item => item.Title == "Overdue task").Status = "Done";
        await db.SaveChangesAsync();
        var refreshedDashboard = await service.GetDashboardAsync(
            organizationId, administratorId, true, true, true, CancellationToken.None);
        Assert.Equal(2, refreshedDashboard.ActiveMembers);
        Assert.Equal(0, refreshedDashboard.FormerMembers);
        Assert.Equal(0, refreshedDashboard.OverdueTasks);
        Assert.Empty(refreshedDashboard.OverdueTaskList!);
    }

    /// <summary>Begrenzt Aufgaben- und Terminlisten im Dashboard auf fünf Einträge in chronologischer Reihenfolge.</summary>
    [Fact]
    public async Task DashboardListsLimitOverdueTasksAndUpcomingEventsToFive()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTimeOffset.UtcNow;
        for (var index = 6; index >= 1; index--)
        {
            db.OrganizationTasks.Add(new OrganizationTask
            {
                TaskId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Title = $"Aufgabe {index}",
                DueAt = today.AddDays(-index),
                Status = "Open"
            });
            db.Events.Add(new Event
            {
                EventId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Title = $"Termin {index}",
                StartsAt = now.AddDays(index),
                EndsAt = now.AddDays(index).AddHours(1)
            });
        }
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        var dashboard = await service.GetDashboardAsync(
            organizationId, administratorId, false, true, true, CancellationToken.None);

        Assert.Equal(6, dashboard.OverdueTasks);
        Assert.Equal(["Aufgabe 6", "Aufgabe 5", "Aufgabe 4", "Aufgabe 3", "Aufgabe 2"],
            dashboard.OverdueTaskList!.Select(item => item.Title));
        Assert.Equal(6, dashboard.UpcomingEvents);
        Assert.Equal(["Termin 1", "Termin 2", "Termin 3", "Termin 4", "Termin 5"],
            dashboard.UpcomingEventList!.Select(item => item.Title));
    }

    /// <summary>Nimmt Aufgaben nur bei Aufgaben-Leserecht in die Änderungsvorschau auf.</summary>
    [Fact]
    public async Task DashboardRecentChangesIncludeTasksWhenTaskReadPermissionIsGranted()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            EntityType = "Task",
            EntityId = Guid.NewGuid(),
            Action = "TaskCreated",
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = "Aufgabe angelegt."
        });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        var withTaskRead = await service.GetDashboardAsync(
            organizationId, administratorId, false, false, true, CancellationToken.None,
            canAdmin: false, canAudit: true);
        var change = Assert.Single(withTaskRead.Changes!);
        Assert.Contains("Aufgabe", change.Label);
        Assert.Contains("angelegt", change.Label);

        var withoutTaskRead = await service.GetDashboardAsync(
            organizationId, administratorId, false, false, false, CancellationToken.None,
            canAdmin: false, canAudit: true);
        Assert.Empty(withoutTaskRead.Changes!);
    }

    [Fact]
    public async Task LoginAndNotificationLogsAreOrganizationScopedAndReadOnly()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var foreignOrganizationId = Guid.NewGuid();
        db.Organizations.Add(Organization(foreignOrganizationId, "Fremder Verein"));
        var administrator = db.Users.Single();
        var service = CreateAdministrationService(db);
        await service.RecordLoginAsync(administrator, "Failed", null, null, CancellationToken.None);
        db.NotificationLogs.AddRange(
            new NotificationLog
            {
                NotificationLogId = Guid.NewGuid(),
                OrganizationId = organizationId,
                RecipientId = administratorId,
                Channel = "Email",
                Status = "Failed",
                CreatedAt = DateTimeOffset.UtcNow
            },
            new NotificationLog
            {
                NotificationLogId = Guid.NewGuid(),
                OrganizationId = foreignOrganizationId,
                RecipientId = Guid.NewGuid(),
                Channel = "Email",
                Status = "Sent",
                CreatedAt = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();

        var loginEntries = await service.GetLoginEntriesAsync(
            organizationId, new AuditLogQuery { Result = "Failed" }, CancellationToken.None);
        var notifications = await service.GetNotificationLogsAsync(
            organizationId, new NotificationLogQuery { Channel = "Email" }, CancellationToken.None);

        Assert.Equal(administratorId, Assert.Single(loginEntries.Items).AdministratorId);
        Assert.Equal("Failed", loginEntries.Items[0].Result);
        Assert.Null(loginEntries.Items[0].IpAddress);
        Assert.Null(loginEntries.Items[0].Device);
        Assert.Equal("Failed", Assert.Single(notifications.Items).Status);
    }

    /// <summary>Ordnet einer Gruppe mehrere Gruppenbeiträge zu und hält jeden Beitrag eindeutig einer Gruppe zugeordnet.</summary>
    [Fact]
    public async Task GroupCanAssignMultipleDepartmentContributionsWithSingleGroupOwnership()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var administration = CreateAdministrationService(db);
        var contributions = new ContributionService(db);
        var member = Member(Guid.NewGuid(), organizationId, "Thomas", "Lehner");
        db.Members.Add(member);
        var football = await administration.CreateGroupAsync(
            organizationId, administratorId, new GroupRequest { Name = "Fußball" }, CancellationToken.None);
        var tennis = await administration.CreateGroupAsync(
            organizationId, administratorId, new GroupRequest { Name = "Tennis" }, CancellationToken.None);
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            GroupId = football.GroupId, MemberId = member.MemberId, ValidFrom = new DateOnly(1975, 9, 22)
        });
        await db.SaveChangesAsync();
        var youth = await contributions.CreateGroupAsync(organizationId, administratorId,
            new("Jugendbeitrag", 60m, "EUR", "FullYear", true, null, "Group"), CancellationToken.None);
        var adults = await contributions.CreateGroupAsync(organizationId, administratorId,
            new("Erwachsenenbeitrag", 120m, "EUR", "FullYear", true, null, "Group"), CancellationToken.None);
        var main = await contributions.CreateGroupAsync(organizationId, administratorId,
            new("Hauptbeitrag", 100m, "EUR", "FullYear", true, null, "Main"), CancellationToken.None);
        Assert.Null(youth.GroupId);

        var updated = await administration.UpdateGroupAsync(organizationId, administratorId, football.GroupId,
            new GroupRequest { ContributionGroupIds = [youth.ContributionGroupId, adults.ContributionGroupId] },
            CancellationToken.None);
        Assert.Equal(2, updated!.ContributionGroupIds!.Count);
        Assert.Contains("Jugendbeitrag", updated.ContributionGroupNames!);
        Assert.Contains("Erwachsenenbeitrag", updated.ContributionGroupNames!);
        Assert.Equal(football.GroupId, (await db.ContributionGroups.AsNoTracking().SingleAsync(item =>
            item.ContributionGroupId == youth.ContributionGroupId)).GroupId);
        Assert.Equal(football.GroupId, (await db.ContributionGroups.AsNoTracking().SingleAsync(item =>
            item.ContributionGroupId == adults.ContributionGroupId)).GroupId);
        Assert.Empty(await db.ContributionGroupAssignments.Where(item => item.MemberId == member.MemberId).ToListAsync());

        var edited = await contributions.UpdateGroupAsync(organizationId, administratorId, youth.ContributionGroupId,
            new("Jugendbeitrag", 72m, "EUR", "FullYear", true, null, "Group"), CancellationToken.None);
        Assert.Equal(football.GroupId, edited!.GroupId);
        Assert.Equal("Fußball", edited.GroupName);
        await Assert.ThrowsAsync<ArgumentException>(() => administration.UpdateGroupAsync(
            organizationId, administratorId, tennis.GroupId,
            new GroupRequest { ContributionGroupIds = [main.ContributionGroupId] }, CancellationToken.None));

        var moved = await administration.UpdateGroupAsync(organizationId, administratorId, tennis.GroupId,
            new GroupRequest { ContributionGroupIds = [adults.ContributionGroupId] }, CancellationToken.None);
        Assert.Equal([adults.ContributionGroupId], moved!.ContributionGroupIds);
        var footballAfterMove = (await administration.ListGroupsAsync(organizationId, CancellationToken.None))
            .Single(item => item.GroupId == football.GroupId);
        Assert.Equal([youth.ContributionGroupId], footballAfterMove.ContributionGroupIds);
        Assert.Equal(tennis.GroupId, (await db.ContributionGroups.AsNoTracking().SingleAsync(item =>
            item.ContributionGroupId == adults.ContributionGroupId)).GroupId);

        var cleared = await administration.UpdateGroupAsync(organizationId, administratorId, football.GroupId,
            new GroupRequest { ContributionGroupIds = [] }, CancellationToken.None);
        Assert.Empty(cleared!.ContributionGroupIds!);
        Assert.Null((await db.ContributionGroups.AsNoTracking().SingleAsync(item =>
            item.ContributionGroupId == youth.ContributionGroupId)).GroupId);
        var mainEdited = await contributions.UpdateGroupAsync(organizationId, administratorId, youth.ContributionGroupId,
            new("Jugendbeitrag", 72m, "EUR", "FullYear", true, null, "Main"), CancellationToken.None);
        Assert.Null(mainEdited!.GroupId);
    }

    [Fact]
    public async Task RecycleBinRequiresConflictConfirmationAndRestoresWithinOrganization()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var groupId = Guid.NewGuid();
        db.Groups.Add(new Group
        {
            GroupId = groupId,
            OrganizationId = organizationId,
            Name = "Sport"
        });
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            GroupId = groupId,
            AdministratorId = administratorId
        });
        await db.SaveChangesAsync();
        var recycleBin = new RecycleBinService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() => recycleBin.TrashAsync(
            organizationId, administratorId, "Group", groupId, false, CancellationToken.None));
        Assert.True(await recycleBin.TrashAsync(
            organizationId, administratorId, "Group", groupId, true, CancellationToken.None));
        Assert.Empty(await recycleBin.ListAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Single(await recycleBin.ListAsync(organizationId, CancellationToken.None));

        var restored = await recycleBin.RestoreAsync(
            organizationId, administratorId, "Group", groupId, CancellationToken.None);
        Assert.Equal(groupId, restored!.EntityId);
        Assert.False(db.Groups.Single(item => item.GroupId == groupId).IsDeleted);
        Assert.Single(db.GroupAssignments);
    }

    [Fact]
    public async Task DataQualityMergeRequiresConfirmationAndResolvesTheFinding()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId) = await SeedOrganizationAndAdministratorAsync(db);
        var firstMemberId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var secondMemberId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        db.Members.AddRange(
            Member(firstMemberId, organizationId, "First", "Active", "same@example.invalid"),
            Member(secondMemberId, organizationId, "Second", "Active", " SAME@example.invalid "));
        await db.SaveChangesAsync();
        var service = new DataQualityService(db);

        Assert.Single(await service.GetFindingsAsync(organizationId, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.MergeMembersAsync(
            organizationId, administratorId,
            new MergeMembersRequest { SourceMemberId = secondMemberId, TargetMemberId = firstMemberId },
            CancellationToken.None));

        Assert.True(await service.MergeMembersAsync(
            organizationId, administratorId,
            new MergeMembersRequest
            {
                SourceMemberId = secondMemberId,
                TargetMemberId = firstMemberId,
                Confirmed = true
            },
            CancellationToken.None));
        var findings = await service.GetFindingsAsync(organizationId, CancellationToken.None);
        Assert.Contains(findings, finding => finding.IsResolved && finding.Code == "DuplicateEmail");
        Assert.True(db.Members.Single(item => item.MemberId == secondMemberId).IsDeleted);
    }

    [Fact]
    public async Task InvitationCreatesActiveAdministratorOnlyAfterTokenAcceptance()
    {
        await using var db = CreateDatabase();
        var (organizationId, inviterId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, inviterId, "administration.read", "administration.write");
        var service = CreateAdministrationService(db);
        var invitation = await service.InviteAdministratorAsync(
            organizationId, inviterId,
            new AdministratorInvitationRequest
            {
                Email = "new.admin@example.invalid",
                FirstName = "New"
            },
            CancellationToken.None);
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.InviteAdministratorAsync(
            organizationId, inviterId,
            new AdministratorInvitationRequest { Email = "new.admin@example.invalid" },
            CancellationToken.None));
        Assert.Contains(
            await service.ListInvitationsAsync(organizationId, CancellationToken.None),
            item => item.Email == "new.admin@example.invalid");
        Assert.Contains(db.AuditEntries, entry => entry.Action == "AdministratorInvited");

        Assert.Contains(
            await service.ListAdministratorsAsync(organizationId, CancellationToken.None),
            administrator => administrator.Email == "admin@example.invalid");
        Assert.True(await service.AcceptAdministratorInvitationAsync(
            new AdministratorInvitationAcceptanceRequest
            {
                Token = invitation.InvitationToken,
                Password = "Strong!Password123"
            },
            CancellationToken.None));
        var invited = Assert.Single(
            await service.ListAdministratorsAsync(organizationId, CancellationToken.None),
            item => item.Email == "new.admin@example.invalid");
        Assert.Equal("Active", invited.Status);
        Assert.Contains(db.AuditEntries, entry => entry.Action == "AdministratorInvitationAccepted");
        Assert.Empty(await service.ListInvitationsAsync(organizationId, CancellationToken.None));
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.InviteAdministratorAsync(
            organizationId, inviterId,
            new AdministratorInvitationRequest { Email = "new.admin@example.invalid" },
            CancellationToken.None));
        Assert.False(await service.AcceptAdministratorInvitationAsync(
            new AdministratorInvitationAcceptanceRequest
            {
                Token = invitation.InvitationToken,
                Password = "Strong!Password123"
            },
            CancellationToken.None));
    }

    /// <summary>Prüft, dass die Einladung per E-Mail mit Einladungslink versendet und maskiert protokolliert wird.</summary>
    [Fact]
    public async Task AdministrationInvitationSendsEmailWithLinkAndLogsIt()
    {
        await using var db = CreateDatabase();
        var (organizationId, inviterId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, inviterId, "administration.read", "administration.write");
        var sender = new RecordingEmailSender();
        var mailer = new AdministrationInvitationMailer(db, sender, new FixedSmtpSettings(), new TestEnvironment());
        var service = CreateAdministrationService(db, mailer);
        var invitation = await service.InviteAdministratorAsync(
            organizationId, inviterId,
            new AdministratorInvitationRequest { Email = "invite@example.invalid", FirstName = "Neu" },
            CancellationToken.None);

        Assert.True(invitation.EmailSent);
        var message = Assert.Single(sender.Messages);
        Assert.Equal("invite@example.invalid", message.Recipient);
        Assert.Contains($"/?invitation={Uri.EscapeDataString(invitation.InvitationToken)}", message.Body);
        Assert.Contains("Administrationskonto", message.Subject + message.Body);
        var log = Assert.Single(db.EmailLogs);
        Assert.Equal("Sent", log.Status);
        Assert.Equal("administration", log.Module);
        Assert.Equal("AdministratorInvitation", log.RelatedEntityType);
        Assert.Equal(invitation.AdministratorInvitationId, log.RelatedEntityId);
        Assert.DoesNotContain(invitation.InvitationToken, log.Body ?? "");
    }

    /// <summary>Prüft, dass ein Einladungsversandfehler die Einladung nicht verhindert und als fehlgeschlagen protokolliert wird.</summary>
    [Fact]
    public async Task AdministrationInvitationMailFailureKeepsInvitationAndLogsFailure()
    {
        await using var db = CreateDatabase();
        var (organizationId, inviterId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, inviterId, "administration.read", "administration.write");
        var sender = new RecordingEmailSender { Fail = true };
        var mailer = new AdministrationInvitationMailer(db, sender, new FixedSmtpSettings(), new TestEnvironment());
        var service = CreateAdministrationService(db, mailer);
        var invitation = await service.InviteAdministratorAsync(
            organizationId, inviterId,
            new AdministratorInvitationRequest { Email = "invite@example.invalid" },
            CancellationToken.None);

        Assert.False(invitation.EmailSent);
        Assert.Contains(await service.ListInvitationsAsync(organizationId, CancellationToken.None),
            item => item.Email == "invite@example.invalid");
        var log = Assert.Single(db.EmailLogs);
        Assert.Equal("Failed", log.Status);
        Assert.DoesNotContain(invitation.InvitationToken, log.Body ?? "");
    }

    /// <summary>Prüft, dass eine früher einem gelöschten Administrationskonto zugeordnete E-Mail-Adresse wiederverwendet werden kann.</summary>
    [Fact]
    public async Task DeletedAdministratorEmailCanBeReusedForNewInvitation()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write");
        var service = CreateAdministrationService(db);
        var firstInvitation = await service.InviteAdministratorAsync(organizationId, actorId,
            new AdministratorInvitationRequest { Email = "reuse@example.invalid" }, CancellationToken.None);
        Assert.True(await service.AcceptAdministratorInvitationAsync(
            new AdministratorInvitationAcceptanceRequest
            {
                Token = firstInvitation.InvitationToken, Password = "Strong!Password123"
            }, CancellationToken.None));
        var firstAdmin = (await service.ListAdministratorsAsync(organizationId, CancellationToken.None))
            .Single(item => item.Email == "reuse@example.invalid");
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.InviteAdministratorAsync(
            organizationId, actorId, new AdministratorInvitationRequest { Email = "reuse@example.invalid" },
            CancellationToken.None));
        Assert.True(await service.DeleteAdministratorAsync(organizationId, actorId, firstAdmin.AdministratorId,
            CancellationToken.None));

        // Nach dem Löschen ist die Adresse frei und kann erneut eingeladen werden.
        var secondInvitation = await service.InviteAdministratorAsync(organizationId, actorId,
            new AdministratorInvitationRequest { Email = "reuse@example.invalid" }, CancellationToken.None);
        Assert.True(await service.AcceptAdministratorInvitationAsync(
            new AdministratorInvitationAcceptanceRequest
            {
                Token = secondInvitation.InvitationToken, Password = "Strong!Password456"
            }, CancellationToken.None));
        var activeAdmins = await service.ListAdministratorsAsync(organizationId, CancellationToken.None);
        Assert.Contains(activeAdmins, item => item.Email == "reuse@example.invalid" &&
            item.AdministratorId != firstAdmin.AdministratorId);
        var deletedAccount = await db.Users.AsNoTracking().SingleAsync(item => item.Id == firstAdmin.AdministratorId);
        Assert.Equal("Deleted", deletedAccount.Status);
        Assert.NotEqual("reuse@example.invalid", deletedAccount.Email);
    }

    /// <summary>Prüft das Löschen eines Kontos samt Entzug von Zuordnungen und Protokollierung.</summary>
    [Fact]
    public async Task AdministratorDeletionMarksAccountDeletedAndRemovesAssignments()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write", "roles.manage", "members.read");
        var targetId = Guid.NewGuid();
        var target = Administrator(organizationId, targetId, "target@example.invalid");
        target.SecurityStamp = "original-stamp";
        db.Users.Add(target);
        var role = new OrganizationRole
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = "Mitglieder lesen",
            Permissions = JsonSerializer.Serialize(new[] { "members.read" })
        };
        db.OrganizationRoles.Add(role);
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId,
            AdministratorId = targetId,
            RoleId = role.RoleId
        });
        db.UserClaims.Add(new Microsoft.AspNetCore.Identity.IdentityUserClaim<Guid>
        {
            UserId = targetId,
            ClaimType = "permission",
            ClaimValue = "members.read"
        });
        var group = new Group
        {
            GroupId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = "Abteilung",
            IsActive = true
        };
        db.Groups.Add(group);
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            GroupId = group.GroupId,
            AdministratorId = targetId
        });
        db.CourseLeaderAssignments.Add(new CourseLeaderAssignment
        {
            CourseLeaderAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            CourseId = Guid.NewGuid(),
            AdministratorId = targetId
        });
        db.DashboardPreferences.Add(new DashboardPreference
        {
            OrganizationId = organizationId,
            AdministratorId = targetId,
            Widgets = "[]"
        });
        db.MemberTablePreferences.Add(new MemberTablePreference
        {
            OrganizationId = organizationId,
            AdministratorId = targetId,
            VisibleColumns = "[]",
            SortField = "LastName",
            SortDirection = "asc"
        });
        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            PasswordResetTokenId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AccountType = "Administrator",
            AccountId = targetId,
            TokenHash = "test-token",
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });
        var task = new OrganizationTask
        {
            TaskId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Title = "Übergabe",
            Status = "Open",
            CreatedBy = actorId,
            AssigneeIds = JsonSerializer.Serialize(new[] { targetId })
        };
        db.OrganizationTasks.Add(task);
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        await Assert.ThrowsAsync<AdministrationConflictException>(() =>
            service.DeleteAdministratorAsync(organizationId, actorId, actorId, CancellationToken.None));
        Assert.True(await service.DeleteAdministratorAsync(organizationId, actorId, targetId, CancellationToken.None));

        var deleted = db.Users.Single(user => user.Id == targetId);
        Assert.Equal("Deleted", deleted.Status);
        Assert.Equal(DateTimeOffset.MaxValue, deleted.LockoutEnd);
        Assert.NotEqual("original-stamp", deleted.SecurityStamp);
        Assert.Empty(db.AdministratorRoleAssignments);
        Assert.DoesNotContain(db.UserClaims, claim => claim.UserId == targetId);
        Assert.Empty(db.GroupAssignments);
        Assert.Empty(db.CourseLeaderAssignments);
        Assert.Empty(db.DashboardPreferences);
        Assert.Empty(db.MemberTablePreferences);
        Assert.Empty(db.PasswordResetTokens);
        Assert.Equal("[]", db.OrganizationTasks.Single().AssigneeIds);
        Assert.DoesNotContain(
            await service.ListAdministratorsAsync(organizationId, CancellationToken.None),
            item => item.AdministratorId == targetId);
        Assert.Null(await service.UpdateAdministratorAsync(
            organizationId, actorId, targetId,
            new AdministratorUpdateRequest { FirstName = "Neu" }, CancellationToken.None));
        Assert.False(await service.DeleteAdministratorAsync(
            organizationId, actorId, targetId, CancellationToken.None));
        Assert.Contains(db.AuditEntries, entry =>
            entry.Action == "AdministratorDeleted" && entry.EntityId == targetId);
    }

    /// <summary>Verwirft eine Rollenvorschau, wenn ein darin aufgeführtes Konto gelöscht wurde.</summary>
    [Fact]
    public async Task RolePreviewIsInvalidatedWhenAffectedAdministratorIsDeleted()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write",
            "roles.manage", "members.read", "members.write");
        var service = CreateAdministrationService(db);
        var role = await service.CreateRoleAsync(
            organizationId, actorId, new RoleRequest("Lesen", ["members.read"]), CancellationToken.None);
        var targetId = Guid.NewGuid();
        db.Users.Add(Administrator(organizationId, targetId, "target@example.invalid"));
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId,
            AdministratorId = targetId,
            RoleId = role.RoleId
        });
        await db.SaveChangesAsync();
        var request = new RoleRequest("Lesen", ["members.read", "members.write"]);
        var preview = await service.PreviewRoleAsync(organizationId, actorId, role.RoleId, request, CancellationToken.None);
        Assert.NotNull(preview);

        Assert.True(await service.DeleteAdministratorAsync(organizationId, actorId, targetId, CancellationToken.None));
        await Assert.ThrowsAsync<AdministrationConflictException>(() => service.UpdateRoleAsync(
            organizationId, actorId, role.RoleId, request with { PreviewToken = preview!.PreviewToken },
            CancellationToken.None));
    }

    /// <summary>Verhindert das Löschen des letzten Kontos mit Rollenverwaltungsrecht.</summary>
    [Fact]
    public async Task LastRoleAdministratorCannotBeDeleted()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        await GrantPermissionsAsync(db, actorId, "administration.read", "administration.write");
        var targetId = Guid.NewGuid();
        db.Users.Add(Administrator(organizationId, targetId, "target@example.invalid"));
        await db.SaveChangesAsync();
        await GrantPermissionsAsync(db, targetId, "administration.read", "administration.write", "roles.manage");
        var service = CreateAdministrationService(db);

        await Assert.ThrowsAsync<AdministrationConflictException>(() =>
            service.DeleteAdministratorAsync(organizationId, actorId, targetId, CancellationToken.None));
        Assert.Equal("Active", db.Users.Single(user => user.Id == targetId).Status);
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    /// <summary>Vergibt die angegebenen direkten Berechtigungen für einen Testakteur.</summary>
    private static async Task GrantPermissionsAsync(WeVereinDbContext db, Guid administratorId, params string[] permissions)
    {
        db.UserClaims.AddRange(permissions.Select(permission => new IdentityUserClaim<Guid>
        {
            UserId = administratorId, ClaimType = "permission", ClaimValue = permission
        }));
        await db.SaveChangesAsync();
    }

    internal static AdministrationService CreateAdministrationService(
        WeVereinDbContext db, AdministrationInvitationMailer? invitationMailer = null)
    {
        var identityOptions = new IdentityOptions();
        identityOptions.Password.RequiredLength = 8;
        identityOptions.Password.RequireDigit = false;
        identityOptions.Password.RequireLowercase = false;
        identityOptions.Password.RequireUppercase = false;
        identityOptions.Password.RequireNonAlphanumeric = false;
        var store = new UserStore<Administrator, IdentityRole<Guid>, WeVereinDbContext, Guid>(db);
        var userManager = new UserManager<Administrator>(
            store,
            Options.Create(identityOptions),
            new PasswordHasher<Administrator>(),
            [new UserValidator<Administrator>()],
            [new PasswordValidator<Administrator>()],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<Administrator>>.Instance);
        return new AdministrationService(db, userManager, new EphemeralDataProtectionProvider(), invitationMailer);
    }

    private static async Task<(Guid OrganizationId, Guid AdministratorId)> SeedOrganizationAndAdministratorAsync(
        WeVereinDbContext db)
    {
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        db.Organizations.Add(Organization(organizationId, "Testverein"));
        db.Users.Add(Administrator(organizationId, administratorId, "admin@example.invalid"));
        await db.SaveChangesAsync();
        return (organizationId, administratorId);
    }

    private static Organization Organization(Guid id, string name, string? abbreviation = null) =>
        new()
        {
            OrganizationId = id,
            Name = name,
            Abbreviation = abbreviation,
            CreatedAt = DateTimeOffset.UtcNow
        };

    private static Administrator Administrator(Guid organizationId, Guid id, string email) =>
        new()
        {
            Id = id,
            OrganizationId = organizationId,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            Status = "Active"
        };

    private static Member Member(
        Guid id, Guid organizationId, string firstName, string status = "Active", string? email = null,
        DateOnly? entryDate = null) =>
        new()
        {
            MemberId = id,
            OrganizationId = organizationId,
            MemberType = "Person",
            FirstName = firstName,
            LastName = "Test",
            PrimaryEmail = email,
            EntryDate = entryDate,
            Status = status
        };

    private static ClaimsPrincipal Principal(Guid organizationId, Guid administratorId) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
            new Claim("organization_id", organizationId.ToString())
        ], "test"));

    private static async Task<bool> AuthorizeAsync(
        WeVereinDbContext db, ClaimsPrincipal principal, string permission)
    {
        var requirement = new PermissionRequirement(permission);
        var context = new AuthorizationHandlerContext([requirement], principal, null);
        await new PermissionAuthorizationHandler(db).HandleAsync(context);
        return context.HasSucceeded;
    }

    private static MemberProfilesController CreateMemberProfilesController(
        WeVereinDbContext db, Guid organizationId, Guid administratorId) =>
        new(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = Principal(organizationId, administratorId)
                }
            }
        };

    /// <summary>Erfasst versendete E-Mails ohne Netzwerkzugriff und kann Versandfehler simulieren.</summary>
    private sealed class RecordingEmailSender : IEmailSender
    {
        public bool Fail { get; set; }
        public List<UiTestEmailMessage> Messages { get; } = [];

        /// <summary>Sendet ohne Anhang und erfasst die Nachricht.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
            CancellationToken cancellationToken) =>
            SendAsync(organizationId, recipientEmail, subject, body, [], cancellationToken);

        /// <summary>Erfasst die Nachricht mit Anhängen oder löst einen Versandfehler aus.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
            IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken)
        {
            if (Fail) throw new SmtpConfigurationException("SMTP nicht verfügbar.");
            Messages.Add(new UiTestEmailMessage(organizationId, recipientEmail, subject, body, attachments.ToArray()));
            return Task.CompletedTask;
        }
    }

    /// <summary>Liefert eine vollständige effektive SMTP-Konfiguration für Versandtests.</summary>
    private sealed class FixedSmtpSettings : ISmtpSettingsService
    {
        /// <summary>Liefert in Tests keine gespeicherten Einstellungen.</summary>
        public Task<SmtpSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Ändert in Tests keine Einstellungen.</summary>
        public Task<SmtpSettingsResponse> UpdateAsync(Guid organizationId, Guid actorId,
            SmtpSettingsUpdateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <summary>Liefert eine effektive SMTP-Konfiguration mit öffentlicher Basis-URL.</summary>
        public Task<EffectiveSmtpSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken) =>
            Task.FromResult(new EffectiveSmtpSettings("smtp.test.invalid", 587, "verein@example.invalid",
                "https://example.invalid", null, null, false));
    }

    /// <summary>Stellt für den SMTP-Versand eine einfache Testumgebung bereit.</summary>
    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "WeVerein.Api.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Production";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
