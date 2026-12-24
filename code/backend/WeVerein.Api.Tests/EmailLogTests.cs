using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

public sealed class EmailLogTests
{
    [Fact]
    public async Task ListFiltersSortsAndScopesEmailLogsToOrganization()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid();
        db.Organizations.AddRange(Organization(organizationId), Organization(otherOrganizationId));
        var earlier = EmailLog(organizationId, "Sent", "Membership", DateTimeOffset.UtcNow.AddDays(-2));
        var later = EmailLog(organizationId, "Sent", "Membership", DateTimeOffset.UtcNow.AddDays(-1));
        db.EmailLogs.AddRange(
            earlier,
            later,
            EmailLog(organizationId, "Failed", "Membership", DateTimeOffset.UtcNow),
            EmailLog(otherOrganizationId, "Sent", "Membership", DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();

        var result = await new EmailLogService(db).GetEmailLogsAsync(
            organizationId,
            new EmailLogQuery
            {
                Module = "Membership",
                Status = "Sent",
                SentAfter = DateTimeOffset.UtcNow.AddDays(-3),
                SentBefore = DateTimeOffset.UtcNow,
                SortDirection = "asc"
            },
            CancellationToken.None);

        Assert.Equal(2, result.TotalCount);
        Assert.Collection(
            result.Items,
            item => Assert.Equal(earlier.EmailLogId, item.EmailLogId),
            item => Assert.Equal(later.EmailLogId, item.EmailLogId));
        Assert.All(result.Items, item =>
        {
            Assert.Equal("member@example.invalid", item.Recipient);
            Assert.Equal("Membership update", item.Subject);
            Assert.NotEqual(default, item.SentAt);
            Assert.Equal("Sent", item.Status);
        });
    }

    [Fact]
    public async Task DetailReturnsBodyOnlyWithinTheOwningOrganization()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        db.Organizations.Add(Organization(organizationId));
        var emailLog = EmailLog(organizationId, "Sent", "Membership", DateTimeOffset.UtcNow);
        emailLog.Body = "Message body";
        db.EmailLogs.Add(emailLog);
        await db.SaveChangesAsync();
        var service = new EmailLogService(db);

        var response = await service.GetEmailLogAsync(
            organizationId, emailLog.EmailLogId, CancellationToken.None);
        var foreignResponse = await service.GetEmailLogAsync(
            Guid.NewGuid(), emailLog.EmailLogId, CancellationToken.None);

        Assert.Equal("Message body", response!.Body);
        Assert.Equal("member@example.invalid", response.Recipient);
        Assert.Equal("Membership update", response.Subject);
        Assert.Equal("Sent", response.Status);
        Assert.Null(foreignResponse);
    }

    [Fact]
    public async Task CreatePersistsEmailLogInTheRequestedOrganization()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        db.Organizations.Add(Organization(organizationId));
        var response = await new EmailLogService(db).CreateEmailLogAsync(
            organizationId,
            new EmailLogRequest(
                "member@example.invalid",
                "Membership update",
                "Queued",
                "Membership",
                "Member",
                Guid.NewGuid(),
                "Message body"),
            CancellationToken.None);

        var stored = await db.EmailLogs.SingleAsync();
        Assert.Equal(organizationId, stored.OrganizationId);
        Assert.Equal(response.EmailLogId, stored.EmailLogId);
        Assert.Equal("Queued", response.Status);
        Assert.Equal("Message body", response.Body);
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static EmailLog EmailLog(
        Guid organizationId, string status, string module, DateTimeOffset sentAt) =>
        new()
        {
            EmailLogId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Recipient = "member@example.invalid",
            Subject = "Membership update",
            SentAt = sentAt,
            Status = status,
            Module = module
        };

    private static Organization Organization(Guid id) =>
        new()
        {
            OrganizationId = id,
            Name = "Test organization",
            CreatedAt = DateTimeOffset.UtcNow
        };
}
