using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Mitgliedschaftsvalidierung, Statussynchronisierung und unveränderliche Historie.</summary>
public sealed class MembershipsControllerTests
{
    /// <summary>Prüft Beginn, Austritt, Profilstatus und Akteur/Zeitpunkt im Änderungsprotokoll.</summary>
    [Fact]
    public async Task MembershipLifecycleUpdatesMemberStatusAndWritesAuditEntries()
    {
        var (controller, dbContext, organizationId, administratorId, member) = CreateController();
        await using var disposableDb = dbContext;

        var createResult = await controller.CreateMembership(
            member.MemberId,
            new MembershipRequest(new DateOnly(2024, 1, 1), null, "Active", [], null),
            CancellationToken.None);
        var created = Assert.IsType<MembershipResponse>(
            Assert.IsType<CreatedAtActionResult>(createResult.Result).Value);
        Assert.Equal("Active", (await dbContext.Members.SingleAsync()).Status);
        Assert.Equal(new DateOnly(2024, 1, 1), created.StartDate);

        var endResult = await controller.UpdateMembership(
            member.MemberId,
            created.MembershipId,
            new MembershipRequest(new DateOnly(2024, 1, 1), new DateOnly(2025, 6, 30), "Ended", [], null),
            CancellationToken.None);
        var ended = Assert.IsType<MembershipResponse>(Assert.IsType<OkObjectResult>(endResult.Result).Value);

        Assert.Equal("Ended", ended.Status);
        Assert.Equal("Former", (await dbContext.Members.SingleAsync()).Status);
        Assert.Equal(new DateOnly(2025, 6, 30), (await dbContext.Members.SingleAsync()).ExitDate);
        var auditEntries = await dbContext.AuditEntries.OrderBy(entry => entry.OccurredAt).ToListAsync();
        Assert.Equal(
            ["MembershipStarted", "GroupAssignmentsEnded", "MembershipEnded"],
            auditEntries.Select(entry => entry.Action));
        Assert.All(auditEntries, entry =>
        {
            Assert.Equal(organizationId, entry.OrganizationId);
            Assert.Equal(administratorId, entry.AdministratorId);
            Assert.Equal(member.MemberId, entry.EntityId);
            Assert.NotEqual(default, entry.OccurredAt);
        });
        // Der Austritt erhält eine eigene Zeile und beendet die Zugehörigkeit zum Hauptverein.
        Assert.Contains(auditEntries, entry => entry.Action == "GroupAssignmentsEnded");
    }

    /// <summary>Prüft, dass ein Enddatum vor dem Beginn keine Mitgliedschaft oder Auditspur ändert.</summary>
    [Fact]
    public async Task InvalidEndDateIsRejectedWithoutChangingMembership()
    {
        var (controller, dbContext, _, _, member) = CreateController();
        await using var disposableDb = dbContext;
        var membership = new Membership
        {
            MembershipId = Guid.NewGuid(),
            OrganizationId = member.OrganizationId,
            MemberId = member.MemberId,
            StartDate = new DateOnly(2024, 1, 1),
            Status = "Active",
            GroupIds = "[]"
        };
        dbContext.Memberships.Add(membership);
        await dbContext.SaveChangesAsync();

        var result = await controller.UpdateMembership(
            member.MemberId,
            membership.MembershipId,
            new MembershipRequest(new DateOnly(2024, 1, 1), new DateOnly(2023, 12, 31), "Ended", [], null),
            CancellationToken.None);

        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value);
        Assert.Contains(nameof(MembershipRequest.EndDate), problem.Errors.Keys);
        Assert.Null((await dbContext.Memberships.SingleAsync()).EndDate);
        Assert.Empty(await dbContext.AuditEntries.ToListAsync());
    }

    /// <summary>Prüft, dass beendete Mitgliedschaften zwingend ein Enddatum enthalten.</summary>
    [Fact]
    public async Task EndedMembershipRequiresAnEndDate()
    {
        var (controller, dbContext, _, _, member) = CreateController();
        await using var disposableDb = dbContext;

        var result = await controller.CreateMembership(
            member.MemberId,
            new MembershipRequest(new DateOnly(2024, 1, 1), null, "Ended", [], null),
            CancellationToken.None);

        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value);
        Assert.Contains(nameof(MembershipRequest.EndDate), problem.Errors.Keys);
        Assert.Empty(await dbContext.Memberships.ToListAsync());
    }

    /// <summary>Erstellt einen Controller, Administrator und Mitglied in einer isolierten Datenbank.</summary>
    private static (MembershipsController Controller, WeVereinDbContext DbContext, Guid OrganizationId, Guid AdministratorId, Member Member) CreateController()
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var dbContext = new WeVereinDbContext(options);
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        var member = new Member
        {
            MemberId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberType = "Person",
            FirstName = "Ada",
            LastName = "Lovelace",
            Status = "Former"
        };
        dbContext.Members.Add(member);
        dbContext.SaveChanges();
        var identity = new ClaimsIdentity(
        [
            new Claim("organization_id", organizationId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
            new Claim("permission", "members.read"),
            new Claim("permission", "members.write")
        ], "test");
        var controller = new MembershipsController(dbContext)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
        return (controller, dbContext, organizationId, administratorId, member);
    }
}
