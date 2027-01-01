using System.Security.Claims;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt ausschließlich im isolierten UI-Testmodus einen deterministischen Datenbank-Reset bereit.</summary>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("api/testdata")]
public sealed class TestDataController(
    WeVereinDbContext dbContext,
    UserManager<Administrator> userManager,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    IServiceProvider services) : ControllerBase
{
    private static readonly Guid OrganizationId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid AdministratorId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid ReaderId = Guid.Parse("10000000-0000-0000-0000-000000000007");
    private static readonly Guid NoAccessId = Guid.Parse("10000000-0000-0000-0000-000000000008");
    private static readonly Guid ActiveMemberId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    private static readonly Guid FormerMemberId = Guid.Parse("10000000-0000-0000-0000-000000000004");
    private static readonly Guid SecondActiveMemberId = Guid.Parse("10000000-0000-0000-0000-000000000009");

    /// <summary>Bestätigt die Bereitschaft der ausschließlich für UI-Tests konfigurierten API.</summary>
    [HttpGet("ready")]
    public async Task<IActionResult> Ready(CancellationToken cancellationToken) =>
        await IsDedicatedTestDatabaseAsync(cancellationToken) ? Ok() : NotFound();

    /// <summary>Liefert ein synthetisches Einladungstoken nur aus dem isolierten UI-Teststack.</summary>
    [HttpGet("member-invitation")]
    public async Task<IActionResult> MemberInvitation([FromQuery] string email, CancellationToken cancellationToken)
    {
        if (!await IsDedicatedTestDatabaseAsync(cancellationToken)) return NotFound();
        var sender = services.GetRequiredService<UiTestInvitationSender>();
        var token = sender.GetToken(email);
        Response.Headers.CacheControl = "no-store";
        return token is null ? NotFound() : Ok(new { token });
    }

    /// <summary>Liefert das zuletzt im isolierten UI-Teststack versendete Passwort-Reset-Token samt Link.</summary>
    [HttpGet("password-reset")]
    public async Task<IActionResult> PasswordReset([FromQuery] string email, CancellationToken cancellationToken)
    {
        if (!await IsDedicatedTestDatabaseAsync(cancellationToken)) return NotFound();
        var sender = services.GetRequiredService<UiTestEmailSender>();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        UiTestEmailMessage? message;
        do
        {
            message = sender.Snapshot()
                .Where(item => string.Equals(item.Recipient, email, StringComparison.OrdinalIgnoreCase) &&
                    item.Subject.Contains("Passwort", StringComparison.OrdinalIgnoreCase))
                .LastOrDefault();
            if (message is not null || DateTimeOffset.UtcNow >= deadline) break;
            await Task.Delay(100, cancellationToken);
        } while (true);
        if (message is null) return NotFound();
        var match = System.Text.RegularExpressions.Regex.Match(
            message.Body, @"https?://\S*passwort-zuruecksetzen=([A-Fa-f0-9]+)");
        if (!match.Success) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return Ok(new { token = match.Groups[1].Value, link = match.Value });
    }

    /// <summary>Liefert den zuletzt im isolierten UI-Teststack versendeten Einladungslink eines Administrationskontos.</summary>
    [HttpGet("administrator-invitation")]
    public async Task<IActionResult> AdministratorInvitation([FromQuery] string email, CancellationToken cancellationToken)
    {
        if (!await IsDedicatedTestDatabaseAsync(cancellationToken)) return NotFound();
        var sender = services.GetRequiredService<UiTestEmailSender>();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        UiTestEmailMessage? message;
        do
        {
            message = sender.Snapshot()
                .Where(item => string.Equals(item.Recipient, email, StringComparison.OrdinalIgnoreCase) &&
                    item.Subject.Contains("Einladung", StringComparison.OrdinalIgnoreCase))
                .LastOrDefault();
            if (message is not null || DateTimeOffset.UtcNow >= deadline) break;
            await Task.Delay(100, cancellationToken);
        } while (true);
        if (message is null) return NotFound();
        var match = System.Text.RegularExpressions.Regex.Match(
            message.Body, @"https?://\S*invitation=([^\s]+)");
        if (!match.Success) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return Ok(new { token = Uri.UnescapeDataString(match.Groups[1].Value), link = match.Value });
    }

    /// <summary>Legt im isolierten UI-Teststack auswertbare Beitragsgruppen, Bankdaten und Mandate für einen SEPA-Lauf an.</summary>
    [HttpPost("sepa-run")]
    public async Task<IActionResult> SeedSepaRun(CancellationToken cancellationToken)
    {
        if (!await IsDedicatedTestDatabaseAsync(cancellationToken)) return NotFound();
        var organization = await dbContext.Organizations.SingleAsync(item =>
            item.OrganizationId == OrganizationId, cancellationToken);
        organization.Settings = """{"allowOrganizationMembers":true,"sepaCreditorIdentifier":"DE98ZZZ09999999999","sepaCreditorIban":"DE89370400440532013000","sepaCreditorName":"UI Testverein","sepaPreNotificationLeadDays":14}""";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var year = today.Year;
        var mainGroup = await dbContext.Groups.SingleAsync(item =>
            item.OrganizationId == OrganizationId && item.IsMainGroup && !item.IsDeleted, cancellationToken);
        var group = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(),
            OrganizationId = OrganizationId,
            Name = "SEPA-Jahresbeitrag",
            AnnualAmount = 120m,
            Currency = "EUR",
            EntryRule = "FullYear",
            IsActive = true,
            Scope = "Main"
        };
        dbContext.ContributionGroups.Add(group);
        foreach (var memberId in new[] { ActiveMemberId, SecondActiveMemberId })
        {
            dbContext.ContributionGroupAssignments.Add(new ContributionGroupAssignment
            {
                ContributionGroupAssignmentId = Guid.NewGuid(),
                OrganizationId = OrganizationId,
                MemberId = memberId,
                ContributionGroupId = group.ContributionGroupId,
                GroupId = mainGroup.GroupId,
                ValidFrom = new DateOnly(year, 1, 1),
                AnnualAmountAtAssignment = group.AnnualAmount,
                EntryRuleAtAssignment = group.EntryRule,
                CurrencyAtAssignment = group.Currency
            });
        }
        var account = new MemberBankAccount
        {
            MemberBankAccountId = Guid.NewGuid(),
            OrganizationId = OrganizationId,
            PayerMemberId = ActiveMemberId,
            AccountHolder = "Ada Lovelace",
            Iban = "DE89370400440532013000"
        };
        dbContext.MemberBankAccounts.Add(account);
        dbContext.DirectDebitMandates.Add(new DirectDebitMandate
        {
            DirectDebitMandateId = Guid.NewGuid(),
            OrganizationId = OrganizationId,
            PayerMemberId = ActiveMemberId,
            MemberBankAccountId = account.MemberBankAccountId,
            MandateReference = "UI-MANDATE-1",
            GrantedAt = new DateOnly(2020, 1, 1),
            Status = "Active"
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        var planned = today.AddDays(30);
        return Ok(new
        {
            groupId = mainGroup.GroupId,
            groupName = mainGroup.Name,
            contributionYear = year,
            plannedCollectionDate = planned.ToString("yyyy-MM-dd"),
            preNotificationLeadDays = 14
        });
    }

    /// <summary>Leert die Anwendungstabellen und legt den stabilen Basissatz transaktional neu an.</summary>
    [HttpPost("reset")]
    public async Task<IActionResult> Reset(CancellationToken cancellationToken)
    {
        if (!await IsDedicatedTestDatabaseAsync(cancellationToken))
        {
            return NotFound();
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var sqlHelper = dbContext.GetService<ISqlGenerationHelper>();
        var tableNames = dbContext.Model.GetEntityTypes()
            .Select(entity => (Name: entity.GetTableName(), Schema: entity.GetSchema()))
            .Where(table => !string.IsNullOrWhiteSpace(table.Name))
            .Distinct()
            .Select(table => sqlHelper.DelimitIdentifier(table.Name!, table.Schema))
            .ToArray();
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA defer_foreign_keys = ON", cancellationToken);
        foreach (var tableName in tableNames)
        {
            await using var command = dbContext.Database.GetDbConnection().CreateCommand();
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = $"DELETE FROM {tableName}";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await dbContext.Database.ExecuteSqlRawAsync("DELETE FROM sqlite_sequence", cancellationToken);
        await SeedBaseDataAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        services.GetRequiredService<UiTestInvitationSender>().Clear();
        if (services.GetService<UiTestEmailSender>() is { } emailSender) emailSender.Clear();
        return NoContent();
    }

    /// <summary>Prüft Konfiguration, tatsächliche Verbindung und die Markierung der isolierten Testdatenbank.</summary>
    private async Task<bool> IsDedicatedTestDatabaseAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue<bool>("EnableTestEndpoints") ||
            !environment.IsEnvironment("Testing") ||
            !UiTestDatabaseGuard.IsAllowed(configuration.GetConnectionString("Database")))
        {
            return false;
        }

        return await UiTestDatabaseGuard.IsMarkedAsync(dbContext, cancellationToken);
    }

    /// <summary>Creates the fixed administrator, active member, former member and membership history.</summary>
    private async Task SeedBaseDataAsync(CancellationToken cancellationToken)
    {
        dbContext.Organizations.Add(new Organization
        {
            OrganizationId = OrganizationId,
            Name = "UI Testverein",
            Settings = """{"allowOrganizationMembers":true}""",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.OrganizationSmtpSettings.Add(new OrganizationSmtpSettings
        {
            OrganizationId = OrganizationId, Host = "smtp.test.invalid", Port = 587,
            From = "verein@example.invalid", PublicBaseUrl = "https://example.invalid",
            UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = AdministratorId
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await MainGroupService.GetOrCreateAsync(dbContext, OrganizationId, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        var administrator = new Administrator
        {
            Id = AdministratorId,
            OrganizationId = OrganizationId,
            UserName = "admin@example.invalid",
            Email = "admin@example.invalid",
            EmailConfirmed = true
        };
        var createResult = await userManager.CreateAsync(administrator, "TestPassword123!");
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create the UI test administrator: {string.Join("; ", createResult.Errors.Select(error => error.Description))}");
        }

        foreach (var permission in new[]
                 {
                     "members.read", "members.write", "contacts.read", "contacts.write", "communications.read", "communications.write",
                     "finance.read", "finance.write", "audit.read", "notifications.read",
                     "meetings.read", "meetings.write",
                     "administration.read", "administration.write", "roles.manage",
                     "tasks.read", "tasks.write", "files.read", "files.write",
                     "courses.read", "courses.write"
                 })
        {
            var claimResult = await userManager.AddClaimAsync(administrator, new Claim("permission", permission));
            if (!claimResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not grant the UI test administrator {permission}: {string.Join("; ", claimResult.Errors.Select(error => error.Description))}");
            }
        }

        var reader = new Administrator
        {
            Id = ReaderId,
            OrganizationId = OrganizationId,
            UserName = "reader@example.invalid",
            Email = "reader@example.invalid",
            EmailConfirmed = true
        };
        var readerResult = await userManager.CreateAsync(reader, "TestPassword123!");
        if (!readerResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create the UI test reader: {string.Join("; ", readerResult.Errors.Select(error => error.Description))}");
        }

        foreach (var permission in new[] { "members.read", "administration.read", "communications.read", "meetings.read" })
        {
            var readerClaimResult = await userManager.AddClaimAsync(reader, new Claim("permission", permission));
            if (!readerClaimResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not grant the UI test reader {permission}: {string.Join("; ", readerClaimResult.Errors.Select(error => error.Description))}");
            }
        }

        var noAccessUser = new Administrator
        {
            Id = NoAccessId,
            OrganizationId = OrganizationId,
            UserName = "noaccess@example.invalid",
            Email = "noaccess@example.invalid",
            EmailConfirmed = true
        };
        var noAccessResult = await userManager.CreateAsync(noAccessUser, "TestPassword123!");
        if (!noAccessResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create the UI test no-access user: {string.Join("; ", noAccessResult.Errors.Select(error => error.Description))}");
        }

        var activeMember = new Member
        {
            MemberId = ActiveMemberId,
            OrganizationId = OrganizationId,
            MemberType = "Person",
            FirstName = "Ada",
            LastName = "Lovelace",
            BirthDate = new DateOnly(1815, 12, 10),
            Address = new MemberAddress { Street = "1 Test Street", City = "London", PostalCode = "SW1A 1AA" },
            PrimaryEmail = "ada@example.invalid",
            EntryDate = new DateOnly(2020, 1, 1),
            Status = "Active",
            Memberships =
            [
                new Membership
                {
                    MembershipId = Guid.Parse("10000000-0000-0000-0000-000000000005"),
                    OrganizationId = OrganizationId,
                    MemberId = ActiveMemberId,
                    StartDate = new DateOnly(2020, 1, 1),
                    Status = "Active",
                    GroupIds = "[]"
                }
            ]
        };
        var formerMember = new Member
        {
            MemberId = FormerMemberId,
            OrganizationId = OrganizationId,
            MemberType = "Company",
            CompanyName = "Analytical Engines GmbH",
            Address = new MemberAddress { Street = "2 Test Street", City = "Berlin", PostalCode = "10115" },
            PrimaryEmail = "office@example.invalid",
            EntryDate = new DateOnly(2018, 1, 1),
            ExitDate = new DateOnly(2021, 12, 31),
            Status = "Former",
            Memberships =
            [
                new Membership
                {
                    MembershipId = Guid.Parse("10000000-0000-0000-0000-000000000006"),
                    OrganizationId = OrganizationId,
                    MemberId = FormerMemberId,
                    StartDate = new DateOnly(2018, 1, 1),
                    EndDate = new DateOnly(2021, 12, 31),
                    Status = "Ended",
                    GroupIds = "[]"
                }
            ]
        };
        var secondActiveMember = new Member
        {
            MemberId = SecondActiveMemberId,
            OrganizationId = OrganizationId,
            MemberType = "Person",
            FirstName = "Grace",
            LastName = "Hopper",
            BirthDate = new DateOnly(1906, 12, 9),
            Address = new MemberAddress { Street = "3 Test Street", City = "New York", PostalCode = "10001" },
            PrimaryEmail = "grace@example.invalid",
            EntryDate = new DateOnly(2021, 1, 1),
            Status = "Active",
            Memberships =
            [
                new Membership
                {
                    MembershipId = Guid.Parse("10000000-0000-0000-0000-000000000010"),
                    OrganizationId = OrganizationId,
                    MemberId = SecondActiveMemberId,
                    StartDate = new DateOnly(2021, 1, 1),
                    Status = "Active",
                    GroupIds = "[]"
                }
            ]
        };
        await MemberNumberAllocator.AssignAsync(dbContext, activeMember, cancellationToken);
        await MemberNumberAllocator.AssignAsync(dbContext, formerMember, cancellationToken);
        await MemberNumberAllocator.AssignAsync(dbContext, secondActiveMember, cancellationToken);
        dbContext.Members.AddRange(activeMember, formerMember, secondActiveMember);
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var member in new[] { activeMember, formerMember, secondActiveMember })
        {
            await MainGroupService.SynchronizeAsync(
                dbContext, OrganizationId, member.MemberId, member.EntryDate, member.ExitDate, cancellationToken);
        }
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
