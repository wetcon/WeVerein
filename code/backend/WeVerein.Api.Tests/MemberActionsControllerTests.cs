using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Auswahlbegrenzung, Teilergebnisse und Auditierung der Mitglieder-Sammelaktion.</summary>
public sealed class MemberActionsControllerTests
{
    /// <summary>Prüft, dass nur gültige Mitglieder der eigenen Organisation beendet und protokolliert werden.</summary>
    [Fact]
    public async Task BulkExitUpdatesOnlyEligibleSelectedMembersAndAuditsTheResult()
    {
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid();
        var activeMember = CreateMember(organizationId, "Active");
        var formerMember = CreateMember(organizationId, "Former");
        var foreignMember = CreateMember(otherOrganizationId, "Active");
        var activeMembership = CreateMembership(activeMember, new DateOnly(2020, 1, 1), "Active");
        var foreignMembership = CreateMembership(foreignMember, new DateOnly(2020, 1, 1), "Active");
        await using var dbContext = CreateDatabase(
            [activeMember, formerMember, foreignMember],
            [activeMembership, foreignMembership]);
        var controller = CreateController(dbContext, organizationId, administratorId);

        var response = await controller.EndMemberships(
            new BulkMemberExitRequest(
                [activeMember.MemberId, formerMember.MemberId, foreignMember.MemberId],
                new DateOnly(2025, 6, 30)),
            CancellationToken.None);

        var result = Assert.IsType<BulkMemberExitResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(2, result.FailedCount);
        Assert.Equal("Former", (await dbContext.Members.SingleAsync(member => member.MemberId == activeMember.MemberId)).Status);
        Assert.Equal(new DateOnly(2025, 6, 30), (await dbContext.Memberships.SingleAsync(item => item.MembershipId == activeMembership.MembershipId)).EndDate);
        Assert.Null((await dbContext.Memberships.SingleAsync(item => item.MembershipId == foreignMembership.MembershipId)).EndDate);
        var entries = await dbContext.AuditEntries.OrderBy(entry => entry.Action).ToListAsync();
        Assert.Contains(entries, entry => entry.Action == "BulkMemberExitStarted" && entry.AdministratorId == administratorId);
        Assert.Contains(entries, entry => entry.Action == "MembershipEnded" && entry.EntityId == activeMember.MemberId);
        Assert.Contains(entries, entry => entry.Action == "BulkMemberExitCompleted" && entry.ChangeSummary.Contains("1 of 3"));
        Assert.All(entries, entry => Assert.NotEqual(default, entry.OccurredAt));
    }

    /// <summary>Prüft, dass eine übergroße Auswahl ohne Audit-Einträge abgewiesen wird.</summary>
    [Fact]
    public async Task BulkExitRejectsOversizedSelectionBeforeStartingBatch()
    {
        var organizationId = Guid.NewGuid();
        await using var dbContext = CreateDatabase([], []);
        var controller = CreateController(dbContext, organizationId, Guid.NewGuid());
        var memberIds = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray();

        var response = await controller.EndMemberships(
            new BulkMemberExitRequest(memberIds, new DateOnly(2025, 6, 30)),
            CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(response.Result);
        Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        Assert.Empty(await dbContext.AuditEntries.ToListAsync());
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank mit Mitgliedern und Mitgliedschaften.</summary>
    private static WeVereinDbContext CreateDatabase(Member[] members, Membership[] memberships)
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var dbContext = new WeVereinDbContext(options);
        dbContext.Members.AddRange(members);
        dbContext.Memberships.AddRange(memberships);
        dbContext.SaveChanges();
        return dbContext;
    }

    /// <summary>Erstellt einen Controller mit den Organisations- und Administrator-Claims.</summary>
    private static MemberActionsController CreateController(
        WeVereinDbContext dbContext,
        Guid organizationId,
        Guid administratorId)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim("organization_id", organizationId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
            new Claim("permission", "members.write")
        ], "test");
        return new MemberActionsController(dbContext)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
    }

    /// <summary>Erstellt einen Mitgliedsdatensatz für einen bestimmten Organisationsstatus.</summary>
    private static Member CreateMember(Guid organizationId, string status) =>
        new()
        {
            MemberId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberType = "Person",
            FirstName = "Test",
            LastName = Guid.NewGuid().ToString("N"),
            Status = status
        };

    /// <summary>Erstellt eine Mitgliedschaft für den zugehörigen Mitgliedsdatensatz.</summary>
    private static Membership CreateMembership(Member member, DateOnly startDate, string status) =>
        new()
        {
            MembershipId = Guid.NewGuid(),
            OrganizationId = member.OrganizationId,
            MemberId = member.MemberId,
            StartDate = startDate,
            Status = status,
            GroupIds = "[]"
        };
}
