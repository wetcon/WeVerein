using System.Security.Claims;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die aus der Mitgliedschaft abgeleitete Zugehörigkeit zum Hauptverein.</summary>
public sealed class MainGroupTests
{
    /// <summary>Mit dem Eintrittsdatum entsteht genau eine Zuordnung zur Gruppe „Hauptverein“.</summary>
    [Fact]
    public async Task MainGroupAssignmentStartsWithEntryDate()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, member) = await SeedAsync(db, new DateOnly(2020, 3, 1));

        var controller = CreateMembershipsController(db, organizationId, administratorId);
        await controller.CreateMembership(
            member.MemberId,
            new MembershipRequest(new DateOnly(2020, 3, 1), null, "Active", [], null),
            CancellationToken.None);

        var group = Assert.Single(await db.Groups.ToListAsync(), item => item.IsMainGroup);
        Assert.Equal("Hauptverein", group.Name);
        var assignment = Assert.Single(await db.GroupAssignments.ToListAsync());
        Assert.Equal(group.GroupId, assignment.GroupId);
        Assert.Equal(new DateOnly(2020, 3, 1), assignment.ValidFrom);
        Assert.Null(assignment.ValidUntil);
    }

    /// <summary>Ein Eintrittsdatum ohne vorhandene Mitgliedschaft erzeugt eine Mitgliedschaft im Hauptverein ab diesem Datum.</summary>
    [Fact]
    public async Task EntryDateCreatesMainMembership()
    {
        await using var db = CreateDatabase();
        var (organizationId, _, member) = await SeedAsync(db, new DateOnly(2020, 3, 1));

        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, member.EntryDate, member.ExitDate, CancellationToken.None);
        await db.SaveChangesAsync();

        var membership = Assert.Single(await db.Memberships.ToListAsync());
        Assert.Equal(member.MemberId, membership.MemberId);
        Assert.Equal(new DateOnly(2020, 3, 1), membership.StartDate);
        Assert.Equal("Active", membership.Status);
    }

    /// <summary>Ein Austritt beendet die Hauptvereinszugehörigkeit und jede weitere Gruppe zum Austrittsdatum.</summary>
    [Fact]
    public async Task ExitEndsMainGroupAndAllOtherAssignments()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, member) = await SeedAsync(db, new DateOnly(2020, 1, 1));
        var mainGroupId = (await db.Groups.SingleAsync(item => item.IsMainGroup)).GroupId;
        var departmentId = Guid.NewGuid();
        db.Groups.Add(new Group { GroupId = departmentId, OrganizationId = organizationId, Name = "Tennis" });
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            GroupId = departmentId,
            MemberId = member.MemberId,
            ValidFrom = new DateOnly(2021, 1, 1)
        });
        db.Memberships.Add(new Membership
        {
            MembershipId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = member.MemberId,
            StartDate = new DateOnly(2020, 1, 1),
            Status = "Active",
            GroupIds = "[]"
        });
        await db.SaveChangesAsync();

        var controller = CreateMembershipsController(db, organizationId, administratorId);
        var membershipId = (await db.Memberships.SingleAsync()).MembershipId;
        var exitDate = new DateOnly(2024, 6, 30);
        var result = await controller.UpdateMembership(
            member.MemberId,
            membershipId,
            new MembershipRequest(new DateOnly(2020, 1, 1), exitDate, "Ended", [], null),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        var assignments = await db.GroupAssignments.OrderBy(item => item.GroupId).ToListAsync();
        Assert.Equal(2, assignments.Count);
        Assert.All(assignments, assignment => Assert.Equal(exitDate, assignment.ValidUntil));
        Assert.Contains(assignments, assignment => assignment.GroupId == mainGroupId);
        Assert.Contains(await db.AuditEntries.ToListAsync(),
            entry => entry.Action == "GroupAssignmentsEnded");
    }

    /// <summary>Die Gruppe „Hauptverein“ kann weder geändert noch manuell zugeordnet oder entfernt werden.</summary>
    [Fact]
    public async Task MainGroupRejectsManualChanges()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, member) = await SeedAsync(db, new DateOnly(2020, 1, 1));
        var service = CreateAdministrationService(db);
        var mainGroup = await MainGroupService.GetOrCreateAsync(db, organizationId, CancellationToken.None);
        await db.SaveChangesAsync();
        var assignment = await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateGroupAsync(
            organizationId, administratorId, mainGroup.GroupId,
            new GroupRequest { Name = "Anderer Name" }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateGroupAsync(
            organizationId, administratorId, mainGroup.GroupId,
            new GroupRequest { ShowInAdmissionForm = true }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AssignGroupAsync(
            organizationId, administratorId, mainGroup.GroupId,
            new GroupAssignmentRequest("Member", member.MemberId), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RemoveGroupAssignmentAsync(
            organizationId, administratorId, mainGroup.GroupId,
            assignment!.GroupAssignmentId, CancellationToken.None));

        var restored = await db.Groups.SingleAsync(item => item.GroupId == mainGroup.GroupId);
        Assert.Equal("Hauptverein", restored.Name);
        Assert.Single(await db.GroupAssignments.ToListAsync());
    }

    /// <summary>Ohne gültige Hauptvereinszugehörigkeit wird keine weitere Gruppenzuordnung gespeichert.</summary>
    [Fact]
    public async Task OtherGroupsRequireMainGroupMembership()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, member) = await SeedAsync(db, entryDate: null);
        var departmentId = Guid.NewGuid();
        db.Groups.Add(new Group { GroupId = departmentId, OrganizationId = organizationId, Name = "Tennis" });
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.AssignGroupAsync(
            organizationId, administratorId, departmentId,
            new GroupAssignmentRequest("Member", member.MemberId), CancellationToken.None));

        Assert.Contains("Hauptverein", exception.Message);
        Assert.Empty(await db.GroupAssignments.ToListAsync());
    }

    /// <summary>Die Zugehörigkeit zum Hauptverein erscheint nur im Profil und nicht bei den weiteren Gruppen.</summary>
    [Fact]
    public async Task ProfileSeparatesMainGroupFromOtherGroups()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, member) = await SeedAsync(db, new DateOnly(2020, 1, 1));
        var departmentId = Guid.NewGuid();
        db.Groups.Add(new Group { GroupId = departmentId, OrganizationId = organizationId, Name = "Tennis" });
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            GroupId = departmentId,
            MemberId = member.MemberId,
            ValidFrom = new DateOnly(2020, 1, 1)
        });
        await db.SaveChangesAsync();
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();

        var controller = CreateProfilesController(db, organizationId, administratorId);
        var profile = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>(
            (await controller.GetMember(member.MemberId, CancellationToken.None)).Result).Value);

        Assert.Equal([departmentId], profile.GroupIds);
        Assert.NotNull(profile.MainMembership);
        Assert.Equal(new DateOnly(2020, 1, 1), profile.MainMembership!.ValidFrom);
    }

    /// <summary>Ein gelöschtes Mitglied nimmt seine Hauptvereinszuordnung in den Papierkorb mit.</summary>
    [Fact]
    public async Task DeletingMemberRemovesMainGroupAssignment()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, member) = await SeedAsync(db, new DateOnly(2020, 1, 1));
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);

        Assert.True(await service.DeleteMemberAsync(
            organizationId, administratorId, member.MemberId, confirmed: true, CancellationToken.None));
        Assert.Empty(await db.GroupAssignments.ToListAsync());
        Assert.Single(await db.Groups.ToListAsync(), item => item.IsMainGroup);
    }

    /// <summary>Die Gruppe „Hauptverein“ kann nicht in den Papierkorb verschoben oder endgültig gelöscht werden.</summary>
    [Fact]
    public async Task MainGroupCannotBeMovedToRecycleBin()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, _) = await SeedAsync(db, new DateOnly(2020, 1, 1));
        var mainGroup = await MainGroupService.GetOrCreateAsync(db, organizationId, CancellationToken.None);
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.TrashAsync(
            organizationId, administratorId, "Group", mainGroup.GroupId, confirmed: true, CancellationToken.None));

        Assert.Contains("Hauptverein", exception.Message);
        Assert.Empty(await db.RecycleBinEntries.ToListAsync());
        Assert.False((await db.Groups.SingleAsync(item => item.GroupId == mainGroup.GroupId)).IsDeleted);
    }

    /// <summary>Ein wiederhergestelltes Mitglied erhält eine fehlende Hauptvereinszuordnung aus dem Eintrittsdatum zurück.</summary>
    [Fact]
    public async Task RestoringMemberRestoresMainGroupAssignment()
    {
        await using var db = CreateDatabase();
        var (organizationId, administratorId, member) = await SeedAsync(db, new DateOnly(2020, 1, 1));
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);

        Assert.True(await service.TrashAsync(
            organizationId, administratorId, "Member", member.MemberId, confirmed: true, CancellationToken.None));
        // Geht die Zuordnung während der Papierkorbphase verloren, stellt die Wiederherstellung sie wieder her.
        db.GroupAssignments.RemoveRange(await db.GroupAssignments.ToListAsync());
        await db.SaveChangesAsync();

        Assert.NotNull(await service.RestoreAsync(
            organizationId, administratorId, "Member", member.MemberId, CancellationToken.None));
        var assignment = Assert.Single(await db.GroupAssignments.ToListAsync());
        Assert.Equal(new DateOnly(2020, 1, 1), assignment.ValidFrom);
        Assert.Equal(member.MemberId, assignment.MemberId);
    }

    /// <summary>Legt Verein, Administrator und ein Mitglied mit optionalem Eintrittsdatum an.</summary>
    private static async Task<(Guid OrganizationId, Guid AdministratorId, Member Member)> SeedAsync(
        WeVereinDbContext db, DateOnly? entryDate)
    {
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        var member = new Member
        {
            MemberId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberType = "Person",
            FirstName = "Ada",
            LastName = "Lovelace",
            EntryDate = entryDate,
            Status = entryDate is null ? "Former" : "Active"
        };
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId,
            Name = "Testverein",
            CreatedAt = DateTimeOffset.UtcNow
        });
        db.Members.Add(member);
        await MainGroupService.GetOrCreateAsync(db, organizationId, CancellationToken.None);
        await db.SaveChangesAsync();
        return (organizationId, administratorId, member);
    }

    /// <summary>Erstellt einen an die Claims des Testadministrators gebundenen Mitgliedschaftscontroller.</summary>
    private static MembershipsController CreateMembershipsController(
        WeVereinDbContext db, Guid organizationId, Guid administratorId) =>
        new(db) { ControllerContext = CreateContext(organizationId, administratorId) };

    /// <summary>Erstellt einen an die Claims des Testadministrators gebundenen Profilcontroller.</summary>
    private static MemberProfilesController CreateProfilesController(
        WeVereinDbContext db, Guid organizationId, Guid administratorId) =>
        new(db) { ControllerContext = CreateContext(organizationId, administratorId) };

    /// <summary>Baut einen Controller-Kontext mit Organisations- und Akteursclaim.</summary>
    private static ControllerContext CreateContext(Guid organizationId, Guid administratorId) =>
        new()
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim("organization_id", organizationId.ToString()),
                    new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
                    new Claim("permission", "members.read"),
                    new Claim("permission", "members.write")
                ], "test"))
            }
        };

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank für einen einzelnen Test.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    /// <summary>Erstellt den Administrationsdienst mit minimaler Identitätskonfiguration.</summary>
    private static AdministrationService CreateAdministrationService(WeVereinDbContext db)
    {
        var store = new Microsoft.AspNetCore.Identity.EntityFrameworkCore.UserStore<Administrator, Microsoft.AspNetCore.Identity.IdentityRole<Guid>, WeVereinDbContext, Guid>(db);
        var userManager = new Microsoft.AspNetCore.Identity.UserManager<Administrator>(
            store,
            Microsoft.Extensions.Options.Options.Create(new Microsoft.AspNetCore.Identity.IdentityOptions()),
            new Microsoft.AspNetCore.Identity.PasswordHasher<Administrator>(),
            [new Microsoft.AspNetCore.Identity.UserValidator<Administrator>()],
            [],
            new Microsoft.AspNetCore.Identity.UpperInvariantLookupNormalizer(),
            new Microsoft.AspNetCore.Identity.IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Microsoft.AspNetCore.Identity.UserManager<Administrator>>.Instance);
        return new AdministrationService(db, userManager, new EphemeralDataProtectionProvider());
    }
}
