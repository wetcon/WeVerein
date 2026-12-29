using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Verifikations- und Sperrregeln mit relationaler SQLite-Datenhaltung.</summary>
public sealed class MemberAccessTests
{
    /// <summary>Verwirft ersetzte Einladungen und geänderte Adressen und sperrt wiederholte Fehlanmeldungen.</summary>
    [Fact]
    public async Task InvitationAndLoginProtectCurrentAddressAndLimitFailures()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid(); var memberId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = org, MemberType = "Person", Status = "Active", PrimaryEmail = "mitglied@example.invalid" });
        await db.SaveChangesAsync();
        var sender = new TestSender();
        var service = new MemberAccessService(db, sender);
        sender.Fail = true;
        await Assert.ThrowsAsync<SmtpConfigurationException>(() => service.InviteAsync(org, actor, memberId, default));
        Assert.Equal("InvitationRequired", (await service.GetAsync(org, memberId, default))!.Status);
        sender.Fail = false;
        Assert.True(await service.InviteAsync(org, actor, memberId, default));
        var first = sender.Token!;
        Assert.True(await service.InviteAsync(org, actor, memberId, default));
        var second = sender.Token!;
        Assert.False(await service.AcceptAsync(new(first, "Beispiel123!"), default));
        var member = await db.Members.SingleAsync();
        member.PrimaryEmail = "anders@example.invalid";
        await db.SaveChangesAsync();
        Assert.False(await service.AcceptAsync(new(second, "Beispiel123!"), default));
        Assert.True(await service.InviteAsync(org, actor, memberId, default));
        Assert.True(await service.AcceptAsync(new(sender.Token!, "Beispiel123!"), default));
        for (var index = 0; index < 5; index++)
            Assert.Null(await service.AuthenticateAsync(new("anders@example.invalid", "FalschesPasswort123!"), default, "192.0.2.10"));
        Assert.Null(await service.AuthenticateAsync(new("anders@example.invalid", "Beispiel123!"), default, "192.0.2.10"));
        Assert.NotNull(await service.AuthenticateAsync(new("anders@example.invalid", "Beispiel123!"), default, "192.0.2.20"));
        foreach (var entry in db.MemberLoginEntries)
            entry.OccurredAt = entry.OccurredAt.AddMinutes(-16);
        await db.SaveChangesAsync();
        Assert.NotNull(await service.AuthenticateAsync(new("anders@example.invalid", "Beispiel123!"), default, "192.0.2.10"));
        Assert.All(await db.AuditEntries.ToListAsync(), entry => Assert.DoesNotContain("anders@example.invalid", entry.ChangeSummary));
        var logs = await db.EmailLogs.AsNoTracking().ToListAsync();
        Assert.Contains(logs, item => item.Status == "Failed" && item.Module == "member-portal");
        Assert.Contains(logs, item => item.Status == "Sent" && item.Module == "member-portal");
        Assert.All(logs, item => Assert.DoesNotContain(sender.Token ?? "", item.Body ?? ""));
        Assert.All(logs, item => Assert.Equal("MemberAccount", item.RelatedEntityType));
    }

    /// <summary>Erneuert den Zugangslink, sperrt das bisherige Passwort und verlangt eine neue Aktivierung.</summary>
    [Fact]
    public async Task ResendingInvitationInvalidatesPreviousPasswordAndSessions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid(); var memberId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = org, MemberType = "Person", Status = "Active", PrimaryEmail = "mitglied@example.invalid" });
        await db.SaveChangesAsync();
        var sender = new TestSender();
        var service = new MemberAccessService(db, sender);

        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ResendInvitationAsync(org, actor, memberId, default));

        Assert.True(await service.InviteAsync(org, actor, memberId, default));
        Assert.True(await service.AcceptAsync(new(sender.Token!, "Beispiel123!"), default));
        var activated = await db.MemberAccounts.AsNoTracking().SingleAsync();
        Assert.NotNull(await service.AuthenticateAsync(new("mitglied@example.invalid", "Beispiel123!"), default));

        Assert.True(await service.ResendInvitationAsync(org, actor, memberId, default));
        var reset = await db.MemberAccounts.AsNoTracking().SingleAsync();
        Assert.NotEqual(activated.SecurityStamp, reset.SecurityStamp);
        Assert.Null(reset.PasswordHash);
        Assert.Null(reset.VerifiedAt);
        Assert.NotNull(reset.InvitationHash);
        Assert.Null(await service.AuthenticateAsync(new("mitglied@example.invalid", "Beispiel123!"), default));

        var newToken = sender.Token!;
        Assert.True(await service.AcceptAsync(new(newToken, "NeuesPasswort123!"), default));
        Assert.NotNull(await service.AuthenticateAsync(new("mitglied@example.invalid", "NeuesPasswort123!"), default));
        Assert.Null(await service.AuthenticateAsync(new("mitglied@example.invalid", "Beispiel123!"), default));
        Assert.Contains(await db.AuditEntries.ToListAsync(), item => item.Action == "MemberInvitationResent");

        await service.BlockAsync(org, actor, memberId, default);
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ResendInvitationAsync(org, actor, memberId, default));
    }

    /// <summary>Protokolliert erfolgreiche, falsche und gesperrte Anmeldungen je Verein und löscht sie mit dem Mitgliederzugang.</summary>
    [Fact]
    public async Task MemberLoginsAreLoggedFilteredAndOrganizationScoped()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid(); var memberId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = org, MemberType = "Person", Status = "Active", PrimaryEmail = "mitglied@example.invalid" });
        await db.SaveChangesAsync();
        var sender = new TestSender();
        var service = new MemberAccessService(db, sender);
        await service.InviteAsync(org, actor, memberId, default);
        await service.AcceptAsync(new(sender.Token!, "Beispiel123!"), default);

        Assert.NotNull(await service.AuthenticateAsync(new("mitglied@example.invalid", "Beispiel123!"), default, "192.0.2.1", "Testgerät"));
        Assert.Null(await service.AuthenticateAsync(new("mitglied@example.invalid", "Falsch123456!"), default));
        await service.BlockAsync(org, actor, memberId, default);
        Assert.Null(await service.AuthenticateAsync(new("mitglied@example.invalid", "Beispiel123!"), default));
        Assert.Null(await service.AuthenticateAsync(new("unbekannt@example.invalid", "Beispiel123!"), default));

        var administration = AdministrationTests.CreateAdministrationService(db);
        var all = await administration.GetMemberLoginEntriesAsync(org, new AuditLogQuery(), default);
        Assert.Equal(["Failed", "Failed", "Succeeded"], all.Items.Select(item => item.Result));
        Assert.All(all.Items, item => Assert.Equal((memberId, "mitglied@example.invalid"), (item.MemberId, item.Email)));
        var succeeded = Assert.Single((await administration.GetMemberLoginEntriesAsync(org, new AuditLogQuery { Result = "Succeeded" }, default)).Items);
        Assert.Equal(("192.0.2.1", "Testgerät"), (succeeded.IpAddress, succeeded.Device));
        Assert.Empty((await administration.GetMemberLoginEntriesAsync(org, new AuditLogQuery { From = DateTimeOffset.UtcNow.AddDays(1) }, default)).Items);
        Assert.Empty((await administration.GetMemberLoginEntriesAsync(Guid.NewGuid(), new AuditLogQuery(), default)).Items);
        Assert.Empty(await db.LoginEntries.ToListAsync());

        db.MemberAccounts.Remove(await db.MemberAccounts.SingleAsync());
        await db.SaveChangesAsync();
        Assert.Empty(await db.MemberLoginEntries.AsNoTracking().ToListAsync());
    }

    /// <summary>Bewahrt das Einladungstoken nur für den isolierten Test auf.</summary>
    private sealed class TestSender : IMemberInvitationSender
    {
        public string? Token { get; private set; }
        public bool Fail { get; set; }

        /// <summary>Erfasst das Token ohne Netzwerkversand.</summary>
        public Task SendAsync(Guid organizationId, string email, string token, CancellationToken cancellationToken)
        {
            if (Fail) throw new SmtpConfigurationException("Test");
            Token = token;
            return Task.CompletedTask;
        }
    }
}
