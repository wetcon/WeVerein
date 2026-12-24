using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft neutrale Passwort-Reset-Anforderungen, Token-Regeln, Sperrstatus und Protokollierung.</summary>
public sealed class PasswordResetTests
{
    private const string OldAdminPassword = "AltesAdminPasswort1!";
    private const string OldMemberPassword = "AltesMitgliedPasswort1!";
    private static readonly PasswordHasher<MemberAccount> MemberHasher = new();

    /// <summary>Prüft unbekannte, unverifizierte und gesperrte Konten, Bereichstrennung, Drosselung und Ablauf.</summary>
    [Fact]
    public async Task PasswordResetRequestsAreNeutralScopedThrottledAndExpire()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var userManager = CreateUserManager(db);
        var data = await SeedAsync(db, userManager);
        var sender = new RecordingEmailSender();
        var service = CreateService(db, userManager, sender, new TestSmtpSettings());
        const string newPassword = "NeuesPasswort123!";

        await service.RequestAdministratorAsync("unbekannt@example.invalid", default);
        await service.RequestMemberAsync("unbekannt@example.invalid", default);
        Assert.Empty(sender.Messages);
        Assert.Empty(await db.PasswordResetTokens.AsNoTracking().ToListAsync());
        Assert.Empty(await db.EmailLogs.AsNoTracking().ToListAsync());

        var account = await db.MemberAccounts.SingleAsync(item => item.MemberAccountId == data.MemberAccountId);
        account.VerifiedAt = null;
        await db.SaveChangesAsync();
        await service.RequestMemberAsync(account.Email, default);
        Assert.Empty(sender.Messages);
        account.VerifiedAt = DateTimeOffset.UtcNow;
        account.IsBlocked = true;
        await db.SaveChangesAsync();
        await service.RequestMemberAsync(account.Email, default);
        Assert.Empty(sender.Messages);
        account.IsBlocked = false;
        await db.SaveChangesAsync();

        await service.RequestMemberAsync(account.Email, default);
        var memberMessage = Assert.Single(sender.Messages);
        Assert.Contains("mitgliederbereich=1&passwort-zuruecksetzen=", memberMessage.Body);
        var memberToken = ExtractToken(memberMessage.Body);
        var memberReset = await db.PasswordResetTokens.AsNoTracking().SingleAsync();
        Assert.Equal(("MemberAccount", data.MemberAccountId), (memberReset.AccountType, memberReset.AccountId));
        Assert.NotEqual(memberToken, memberReset.TokenHash);
        Assert.Equal(64, memberReset.TokenHash.Length);
        Assert.InRange((memberReset.ExpiresAt - memberReset.CreatedAt).TotalMinutes, 59.9, 60.1);
        var memberLog = await db.EmailLogs.AsNoTracking().SingleAsync();
        Assert.Equal(("member-portal", "MemberAccount", "Sent"),
            (memberLog.Module, memberLog.RelatedEntityType, memberLog.Status));
        Assert.DoesNotContain(memberToken, memberLog.Body);
        Assert.Contains("[Link geschwärzt]", memberLog.Body);

        sender.Messages.Clear();
        await service.RequestAdministratorAsync("admin@example.invalid", default);
        var adminMessage = Assert.Single(sender.Messages);
        Assert.DoesNotContain("mitgliederbereich", adminMessage.Body);
        var adminToken = ExtractToken(adminMessage.Body);
        var adminReset = await db.PasswordResetTokens.AsNoTracking()
            .SingleAsync(item => item.AccountType == "Administrator");
        Assert.Equal((data.OrganizationId, data.AdministratorId), (adminReset.OrganizationId, adminReset.AccountId));
        Assert.False(await service.ConfirmMemberAsync(adminToken, newPassword, default));
        Assert.False(await service.ConfirmAdministratorAsync(memberToken, newPassword, default));

        sender.Messages.Clear();
        await service.RequestAdministratorAsync("admin@example.invalid", default);
        Assert.Empty(sender.Messages);
        var throttled = await db.PasswordResetTokens.SingleAsync(item => item.AccountType == "Administrator");
        throttled.CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-2);
        await db.SaveChangesAsync();
        await service.RequestAdministratorAsync("admin@example.invalid", default);
        var replacement = Assert.Single(sender.Messages);
        var replacementToken = ExtractToken(replacement.Body);
        Assert.NotEqual(adminToken, replacementToken);
        Assert.False(await service.ConfirmAdministratorAsync(adminToken, newPassword, default));
        Assert.True(await service.ConfirmAdministratorAsync(replacementToken, newPassword, default));

        var expiring = await db.PasswordResetTokens.SingleAsync(item => item.AccountType == "MemberAccount");
        expiring.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        Assert.False(await service.ConfirmMemberAsync(memberToken, newPassword, default));
        Assert.False(await service.ConfirmMemberAsync("ungueltig", newPassword, default));
    }

    /// <summary>Prüft Passwortregeln, Sicherheitsstempel, Fehlversuchssperre und erhaltene administrative Sperren.</summary>
    [Fact]
    public async Task PasswordResetConfirmUpdatesCredentialsAndKeepsAdministrativeBlocks()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var userManager = CreateUserManager(db);
        var data = await SeedAsync(db, userManager);
        var sender = new RecordingEmailSender();
        var service = CreateService(db, userManager, sender, new TestSmtpSettings());

        var administrator = await db.Users.SingleAsync(item => item.Id == data.AdministratorId);
        administrator.Status = "Inactive";
        await db.SaveChangesAsync();
        await service.RequestAdministratorAsync("admin@example.invalid", default);
        Assert.Empty(sender.Messages);
        administrator.Status = "Active";
        await db.SaveChangesAsync();
        await service.RequestAdministratorAsync("admin@example.invalid", default);
        var adminToken = ExtractToken(Assert.Single(sender.Messages).Body);
        administrator.AccessFailedCount = 4;
        administrator.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10);
        administrator.Status = "Inactive";
        await db.SaveChangesAsync();
        var oldAdminStamp = administrator.SecurityStamp;
        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfirmAdministratorAsync(adminToken, "zu-kurz", default));
        Assert.NotNull(await db.PasswordResetTokens.AsNoTracking().SingleOrDefaultAsync(item => item.AccountType == "Administrator"));
        Assert.True(await service.ConfirmAdministratorAsync(adminToken, "NeuesAdminPasswort1!", default));
        db.ChangeTracker.Clear();
        var updatedAdmin = await db.Users.AsNoTracking().SingleAsync(item => item.Id == data.AdministratorId);
        Assert.NotEqual(oldAdminStamp, updatedAdmin.SecurityStamp);
        Assert.Equal("Inactive", updatedAdmin.Status);
        Assert.Null(updatedAdmin.LockoutEnd);
        Assert.Equal(0, updatedAdmin.AccessFailedCount);
        var adminHasher = new PasswordHasher<Administrator>();
        Assert.NotEqual(PasswordVerificationResult.Failed,
            adminHasher.VerifyHashedPassword(updatedAdmin, updatedAdmin.PasswordHash!, "NeuesAdminPasswort1!"));
        Assert.Equal(PasswordVerificationResult.Failed,
            adminHasher.VerifyHashedPassword(updatedAdmin, updatedAdmin.PasswordHash!, OldAdminPassword));
        Assert.Empty(await db.PasswordResetTokens.AsNoTracking().Where(item => item.AccountType == "Administrator").ToListAsync());
        Assert.False(await service.ConfirmAdministratorAsync(adminToken, "AnderesPasswort123!", default));

        sender.Messages.Clear();
        await service.RequestMemberAsync("mitglied@example.invalid", default);
        var memberToken = ExtractToken(Assert.Single(sender.Messages).Body);
        var account = await db.MemberAccounts.SingleAsync(item => item.MemberAccountId == data.MemberAccountId);
        account.FailedLogins = 3;
        account.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(10);
        account.IsBlocked = true;
        await db.SaveChangesAsync();
        var oldMemberStamp = account.SecurityStamp;
        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfirmMemberAsync(memberToken, "zu-kurz", default));
        Assert.True(await service.ConfirmMemberAsync(memberToken, "NeuesMitgliedPasswort1!", default));
        db.ChangeTracker.Clear();
        var updatedAccount = await db.MemberAccounts.AsNoTracking().SingleAsync(item => item.MemberAccountId == data.MemberAccountId);
        Assert.NotEqual(oldMemberStamp, updatedAccount.SecurityStamp);
        Assert.Equal(0, updatedAccount.FailedLogins);
        Assert.Null(updatedAccount.LockedUntil);
        Assert.True(updatedAccount.IsBlocked);
        Assert.NotNull(updatedAccount.VerifiedAt);
        Assert.NotEqual(PasswordVerificationResult.Failed,
            MemberHasher.VerifyHashedPassword(updatedAccount, updatedAccount.PasswordHash!, "NeuesMitgliedPasswort1!"));
        Assert.Equal(PasswordVerificationResult.Failed,
            MemberHasher.VerifyHashedPassword(updatedAccount, updatedAccount.PasswordHash!, OldMemberPassword));
    }

    /// <summary>Prüft neutrale Fehlerbehandlung, Token-Entfernung und maskierte Protokollierung bei SMTP-Fehlern.</summary>
    [Fact]
    public async Task PasswordResetMailFailuresRemoveTokensAndLogWithoutSecrets()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var userManager = CreateUserManager(db);
        await SeedAsync(db, userManager);
        var sender = new RecordingEmailSender { Fail = true };
        var service = CreateService(db, userManager, sender, new TestSmtpSettings());

        await service.RequestMemberAsync("mitglied@example.invalid", default);
        await service.RequestAdministratorAsync("admin@example.invalid", default);
        Assert.Empty(sender.Messages);
        Assert.Empty(await db.PasswordResetTokens.AsNoTracking().ToListAsync());
        var logs = await db.EmailLogs.AsNoTracking().OrderBy(item => item.Module).ToListAsync();
        Assert.Equal(["administration", "member-portal"], logs.Select(item => item.Module));
        Assert.All(logs, log =>
        {
            Assert.Equal("Failed", log.Status);
            Assert.NotNull(log.ErrorMessage);
            Assert.Contains("[Link geschwärzt]", log.Body);
            Assert.DoesNotContain("passwort-zuruecksetzen=", log.Body);
            Assert.DoesNotMatch(@"[A-Fa-f0-9]{64}", log.Body!);
        });
    }

    /// <summary>Legt Verein, aktives Administrationskonto und verifizierten Mitgliederzugang im Testschema an.</summary>
    private static async Task<SeedData> SeedAsync(WeVereinDbContext db, UserManager<Administrator> userManager)
    {
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var memberAccountId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        await db.SaveChangesAsync();
        var administrator = new Administrator
        {
            Id = administratorId, OrganizationId = organizationId, Email = "admin@example.invalid",
            UserName = "admin@example.invalid", EmailConfirmed = true, Status = "Active"
        };
        var created = await userManager.CreateAsync(administrator, OldAdminPassword);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(item => item.Description)));
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person",
            FirstName = "Ada", LastName = "Lovelace", Status = "Active", PrimaryEmail = "mitglied@example.invalid"
        });
        var account = new MemberAccount
        {
            MemberAccountId = memberAccountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "mitglied@example.invalid", NormalizedEmail = "MITGLIED@EXAMPLE.INVALID",
            VerifiedAt = DateTimeOffset.UtcNow, SecurityStamp = Guid.NewGuid()
        };
        account.PasswordHash = MemberHasher.HashPassword(account, OldMemberPassword);
        db.MemberAccounts.Add(account);
        await db.SaveChangesAsync();
        return new SeedData(organizationId, administratorId, memberId, memberAccountId);
    }

    /// <summary>Erstellt einen UserManager mit denselben Passwortregeln wie die Anwendung.</summary>
    private static UserManager<Administrator> CreateUserManager(WeVereinDbContext db)
    {
        var identityOptions = new IdentityOptions();
        identityOptions.Password.RequiredLength = 12;
        identityOptions.Password.RequireDigit = true;
        identityOptions.Password.RequireLowercase = true;
        identityOptions.Password.RequireUppercase = true;
        identityOptions.Password.RequireNonAlphanumeric = true;
        var store = new UserStore<Administrator, IdentityRole<Guid>, WeVereinDbContext, Guid>(db);
        return new UserManager<Administrator>(
            store, Options.Create(identityOptions), new PasswordHasher<Administrator>(),
            [new UserValidator<Administrator>()], [new PasswordValidator<Administrator>()],
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(), NullLogger<UserManager<Administrator>>.Instance);
    }

    /// <summary>Erstellt den Passwort-Reset-Dienst mit dem angegebenen Testversand.</summary>
    private static PasswordResetService CreateService(
        WeVereinDbContext db, UserManager<Administrator> userManager,
        RecordingEmailSender sender, TestSmtpSettings settings) =>
        new(db, userManager, sender, settings, new TestEnvironment(), NullLogger<PasswordResetService>.Instance);

    /// <summary>Liest den Klartext-Token aus dem Link im E-Mail-Text.</summary>
    private static string ExtractToken(string body)
    {
        var match = Regex.Match(body, @"passwort-zuruecksetzen=([A-Fa-f0-9]+)");
        Assert.True(match.Success, "Der Reset-Link enthält kein Token.");
        return match.Groups[1].Value;
    }

    private sealed record SeedData(Guid OrganizationId, Guid AdministratorId, Guid MemberId, Guid MemberAccountId);

    /// <summary>Erfasst versendete Testmails und kann einen SMTP-Fehler simulieren.</summary>
    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<UiTestEmailMessage> Messages { get; } = [];
        public bool Fail { get; set; }

        /// <summary>Erfasst die Nachricht oder wirft einen simulierten SMTP-Konfigurationsfehler.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken)
        {
            if (Fail) throw new SmtpConfigurationException("SMTP ist nicht konfiguriert.");
            Messages.Add(new UiTestEmailMessage(organizationId, recipientEmail, subject, body));
            return Task.CompletedTask;
        }
    }

    /// <summary>Liefert eine feste öffentliche Basis-URL für Reset-Links.</summary>
    private sealed class TestSmtpSettings : ISmtpSettingsService
    {
        /// <summary>Wird im Test nicht gelesen.</summary>
        public Task<SmtpSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Wird im Test nicht verwendet.</summary>
        public Task<SmtpSettingsResponse> UpdateAsync(Guid organizationId, Guid actorId, SmtpSettingsUpdateRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Liefert die effektive Konfiguration mit gültiger Basis-URL.</summary>
        public Task<EffectiveSmtpSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken) =>
            Task.FromResult(new EffectiveSmtpSettings("smtp.test.invalid", 587, "verein@example.invalid",
                "https://app.example.invalid", null, null, false));
    }

    /// <summary>Stellt eine nicht als Development laufende Testumgebung bereit.</summary>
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
