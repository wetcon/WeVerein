using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

public sealed class AuditEntriesTests
{
    [Fact]
    public async Task FiltersAreAppliedWithinTheCurrentOrganization()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var entityId = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero);
        db.AuditEntries.AddRange(
            Entry(organizationId, actorId, entityId, occurredAt, "Member", "Updated"),
            Entry(organizationId, actorId, Guid.NewGuid(), occurredAt.AddDays(-1), "Member", "Updated"),
            Entry(organizationId, actorId, Guid.NewGuid(), occurredAt, "Group", "Updated"),
            Entry(organizationId, actorId, Guid.NewGuid(), occurredAt, "Member", "Created"),
            Entry(Guid.NewGuid(), actorId, Guid.NewGuid(), occurredAt, "Member", "Updated"));
        await db.SaveChangesAsync();

        var service = new AuditEntryService(db);
        var result = await service.GetEntriesAsync(organizationId, new AuditEntryQuery
        {
            From = new DateTimeOffset(2026, 3, 10, 11, 0, 0, TimeSpan.FromHours(1)),
            To = occurredAt,
            EntityType = "Member",
            Action = "Updated"
        }, CancellationToken.None);

        var entry = Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(actorId, entry.ActorId);
        Assert.Equal(entityId, entry.EntityId);
        Assert.Equal("Member", entry.EntityType);
        Assert.Equal(occurredAt, entry.OccurredAt);
    }

    [Fact]
    public async Task PaginationUsesNewestEntriesFirst()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero);
        var middleId = Guid.NewGuid();
        db.AuditEntries.AddRange(
            Entry(organizationId, Guid.NewGuid(), Guid.NewGuid(), occurredAt.AddDays(-1), "Member", "Updated"),
            Entry(organizationId, Guid.NewGuid(), middleId, occurredAt, "Member", "Updated"),
            Entry(organizationId, Guid.NewGuid(), Guid.NewGuid(), occurredAt.AddDays(1), "Member", "Updated"));
        await db.SaveChangesAsync();

        var result = await new AuditEntryService(db).GetEntriesAsync(
            organizationId, new AuditEntryQuery { Page = 2, PageSize = 1 }, CancellationToken.None);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(middleId, Assert.Single(result.Items).EntityId);
    }

    [Fact]
    public async Task RejectsInvalidRangeAndPagination()
    {
        await using var db = CreateDatabase();
        var controller = CreateController(db, Guid.NewGuid());
        var result = await controller.GetEntries(new AuditEntryQuery
        {
            From = new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero),
            To = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
            Page = 0,
            PageSize = 101
        }, CancellationToken.None);

        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value);
        Assert.Contains(nameof(AuditEntryQuery.To), problem.Errors.Keys);
        Assert.Contains(nameof(AuditEntryQuery.Page), problem.Errors.Keys);
        Assert.Contains(nameof(AuditEntryQuery.PageSize), problem.Errors.Keys);
    }

    [Fact]
    public async Task RejectsMissingOrganization()
    {
        await using var db = CreateDatabase();
        var controller = CreateController(db, null);

        var result = await controller.GetEntries(new AuditEntryQuery(), CancellationToken.None);

        Assert.IsType<ForbidResult>(result.Result);
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static AuditEntriesController CreateController(WeVereinDbContext db, Guid? organizationId)
    {
        var claims = organizationId is null
            ? Array.Empty<Claim>()
            : [new Claim("organization_id", organizationId.Value.ToString())];
        return new AuditEntriesController(new AuditEntryService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
                }
            }
        };
    }

    private static AuditEntry Entry(
        Guid organizationId,
        Guid actorId,
        Guid entityId,
        DateTimeOffset occurredAt,
        string entityType,
        string action) =>
        new()
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            EntityId = entityId,
            EntityType = entityType,
            Action = action,
            OccurredAt = occurredAt,
            ChangeSummary = "Test"
        };
}
