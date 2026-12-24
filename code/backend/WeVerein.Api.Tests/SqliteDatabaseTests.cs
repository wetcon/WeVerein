using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft datenbankspezifische Abfragen und Migrationen mit einer isolierten SQLite-Datenbank.</summary>
public sealed class SqliteDatabaseTests
{
    /// <summary>Verlangt eine Bestätigung und widerruft vorhandene Sitzungen beim Verschieben eines Mitglieds.</summary>
    [Fact]
    public async Task MemberTrashRequiresConfirmationAndInvalidatesSessions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid(); var memberId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Test" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        var account = new MemberAccount { MemberAccountId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId,
            Email = "test@example.invalid", NormalizedEmail = "TEST@EXAMPLE.INVALID" };
        db.MemberAccounts.Add(account);
        await db.SaveChangesAsync();
        var originalStamp = account.SecurityStamp;
        var service = new RecycleBinService(db);
        await Assert.ThrowsAsync<ArgumentException>(() => service.TrashAsync(organizationId, actorId, "Member", memberId, false, default));
        Assert.False((await db.Members.SingleAsync()).IsDeleted);
        Assert.Equal(originalStamp, account.SecurityStamp);
        Assert.True(await service.TrashAsync(organizationId, actorId, "Member", memberId, true, default));
        Assert.True((await db.Members.SingleAsync()).IsDeleted);
        Assert.NotEqual(originalStamp, account.SecurityStamp);
        Assert.NotNull(await service.RestoreAsync(organizationId, actorId, "Member", memberId, default));
        Assert.False((await db.Members.SingleAsync()).IsDeleted);
        Assert.NotEqual(originalStamp, account.SecurityStamp);
    }

    /// <summary>Löscht zulässige Mitglieder, meldet Zahler für andere und fremde Mitglieder einzeln und protokolliert den Sammellauf.</summary>
    [Fact]
    public async Task BulkMemberTrashMovesEligibleMembersAndReportsBlockedMembers()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var eligibleId = Guid.NewGuid();
        var blockedPayerId = Guid.NewGuid();
        var payingMemberId = Guid.NewGuid();
        var foreignMemberId = Guid.NewGuid();
        db.Organizations.AddRange(
            new Organization { OrganizationId = organizationId, Name = "Test", CreatedAt = DateTimeOffset.UtcNow },
            new Organization { OrganizationId = otherOrganizationId, Name = "Andere Organisation", CreatedAt = DateTimeOffset.UtcNow });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Members.AddRange(
            new Member { MemberId = eligibleId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" },
            new Member { MemberId = blockedPayerId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" },
            new Member { MemberId = payingMemberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" },
            new Member { MemberId = foreignMemberId, OrganizationId = otherOrganizationId, MemberType = "Person", Status = "Active" });
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment
        {
            OrganizationId = organizationId,
            MemberId = payingMemberId,
            PayerMemberId = blockedPayerId
        });
        await db.SaveChangesAsync();

        var service = new RecycleBinService(db);
        var memberIds = new[] { eligibleId, blockedPayerId, foreignMemberId };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TrashMembersAsync(organizationId, actorId, memberIds, false, CancellationToken.None));
        Assert.Empty(await db.AuditEntries.ToListAsync());

        var result = await service.TrashMembersAsync(
            organizationId, actorId, memberIds, true, CancellationToken.None);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(2, result.FailedCount);
        Assert.Collection(result.Items,
            item => { Assert.Equal(eligibleId, item.MemberId); Assert.True(item.Succeeded); Assert.Null(item.Error); },
            item => { Assert.Equal(blockedPayerId, item.MemberId); Assert.False(item.Succeeded); Assert.Contains("Zahler für andere Mitglieder", item.Error); },
            item => { Assert.Equal(foreignMemberId, item.MemberId); Assert.False(item.Succeeded); Assert.Equal("Mitglied ist nicht verfügbar.", item.Error); });
        Assert.False(await db.Members.AnyAsync(item => item.MemberId == eligibleId));
        Assert.True(await db.Members.AnyAsync(item => item.MemberId == blockedPayerId));
        Assert.Single(await db.ContributionPayerAssignments.ToListAsync());
        Assert.Empty(await service.ListAsync(organizationId, CancellationToken.None));
        var auditEntries = await db.AuditEntries.ToListAsync();
        Assert.Contains(auditEntries, item => item.Action == "BulkMemberDeleteStarted" && item.ChangeSummary.Contains("RequestedCount=3"));
        Assert.Contains(auditEntries, item => item.Action == "EntityPermanentlyDeleted" && item.EntityId == eligibleId);
        Assert.Contains(auditEntries, item => item.Action == "BulkMemberDeleteCompleted" && item.ChangeSummary.Contains("SucceededCount=1"));
    }

    /// <summary>Entfernt ein Mitglied atomar samt Gruppen und eigenen Finanzdaten und löst fremde Beziehungen.</summary>
    [Fact]
    public async Task ImmediateMemberDeletionRemovesDependenciesAndPreservesOtherMembers()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid(); var id = Guid.NewGuid(); var other = Guid.NewGuid();
        var group = Guid.NewGuid(); var bank = Guid.NewGuid(); var payer = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Test" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        db.Members.AddRange(new Member { MemberId = id, OrganizationId = org, MemberType = "Person", Status = "Active" },
            new Member { MemberId = other, OrganizationId = org, MemberType = "Person", Status = "Active" });
        db.Groups.Add(new Group { GroupId = group, OrganizationId = org, Name = "Gruppe" });
        db.GroupAssignments.AddRange(
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = org, GroupId = group, MemberId = id },
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = org, GroupId = group, MemberId = other });
        db.MemberAccounts.Add(new MemberAccount { MemberAccountId = Guid.NewGuid(), OrganizationId = org, MemberId = id,
            Email = "test@example.invalid", NormalizedEmail = "TEST@EXAMPLE.INVALID" });
        db.Contacts.Add(new Contact { ContactId = Guid.NewGuid(), OrganizationId = org, MemberId = id, ContactType = "Person" });
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment { OrganizationId = org, MemberId = id, PayerMemberId = other });
        db.MemberBankAccounts.Add(new MemberBankAccount { MemberBankAccountId = bank, OrganizationId = org, PayerMemberId = id, Iban = "DE89370400440532013000" });
        db.ExternalPayers.Add(new ExternalPayer { ExternalPayerId = payer, OrganizationId = org, Name = "Extern" });
        db.DirectDebitMandates.AddRange(
            new DirectDebitMandate { DirectDebitMandateId = Guid.NewGuid(), OrganizationId = org, PayerMemberId = id, MemberBankAccountId = bank, MandateReference = "OWN", Status = "Active" },
            new DirectDebitMandate { DirectDebitMandateId = Guid.NewGuid(), OrganizationId = org, ExternalPayerId = payer, MemberBankAccountId = bank, MandateReference = "OTHER", Status = "Active" });
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);
        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteMemberAsync(org, actor, id, false, default));
        Assert.True(await db.Members.AnyAsync(item => item.MemberId == id));
        Assert.True(await service.DeleteMemberAsync(org, actor, id, true, default));
        db.ChangeTracker.Clear();
        Assert.Equal(other, Assert.Single(await db.Members.ToListAsync()).MemberId);
        Assert.Equal(other, Assert.Single(await db.GroupAssignments.ToListAsync()).MemberId);
        Assert.Null(Assert.Single(await db.Contacts.ToListAsync()).MemberId);
        Assert.Empty(await db.ContributionPayerAssignments.ToListAsync());
        Assert.Empty(await db.MemberAccounts.ToListAsync());
        Assert.Empty(await db.MemberBankAccounts.ToListAsync());
        var remainingMandate = Assert.Single(await db.DirectDebitMandates.ToListAsync());
        Assert.Null(remainingMandate.MemberBankAccountId);
        Assert.True(remainingMandate.RequiresReview);
        Assert.Empty(await db.RecycleBinEntries.ToListAsync());
    }

    /// <summary>Weist unbestätigte, leere, zu große oder doppelte Papierkorbauswahlen ohne Audit-Eintrag zurück.</summary>
    [Fact]
    public async Task BulkMemberTrashRejectsUnconfirmedOrInvalidSelectionBeforeAudit()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.EnsureCreatedAsync();
        var service = new RecycleBinService(db);
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var oversizedSelection = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TrashMembersAsync(organizationId, actorId, [memberId], false, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TrashMembersAsync(organizationId, actorId, [], true, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TrashMembersAsync(organizationId, actorId, oversizedSelection, true, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TrashMembersAsync(organizationId, actorId, [memberId, memberId], true, CancellationToken.None));
        Assert.Empty(await db.AuditEntries.ToListAsync());
    }

    /// <summary>Entfernt bei bestätigter endgültiger Mitgliederlöschung zugehörige Gruppen- und Feldwerte.</summary>
    [Fact]
    public async Task PermanentMemberDeletionRemovesAssignmentsAndCustomValues()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Test", CreatedAt = DateTimeOffset.UtcNow });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Gruppe" });
        db.GroupAssignments.Add(new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberId });
        db.MemberAccounts.Add(new MemberAccount { MemberAccountId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId,
            Email = "legacy@example.invalid", NormalizedEmail = "LEGACY@EXAMPLE.INVALID" });
        db.Contacts.Add(new Contact { ContactId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId, ContactType = "Person" });
        db.CustomFieldDefinitions.Add(new CustomFieldDefinition { CustomFieldId = fieldId, OrganizationId = organizationId, EntityType = "Member", Label = "Feld", FieldType = "Text" });
        db.CustomFieldValues.Add(new CustomFieldValue { CustomFieldValueId = Guid.NewGuid(), OrganizationId = organizationId, EntityType = "Member", EntityId = memberId, CustomFieldId = fieldId, Value = "Wert" });
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);
        await service.TrashAsync(organizationId, actorId, "Member", memberId, true, CancellationToken.None);
        var entry = Assert.Single(await service.ListAsync(organizationId, CancellationToken.None));
        Assert.True(await service.PermanentlyDeleteAsync(organizationId, actorId, entry.RecycleBinEntryId, true, CancellationToken.None));
        Assert.Empty(await db.Members.ToListAsync());
        Assert.Empty(await db.GroupAssignments.ToListAsync());
        Assert.Empty(await db.CustomFieldValues.ToListAsync());
        Assert.Empty(await db.MemberAccounts.ToListAsync());
        Assert.Null(Assert.Single(await db.Contacts.ToListAsync()).MemberId);
        Assert.Contains(await db.AuditEntries.ToListAsync(), item => item.Action == "EntityPermanentlyDeleted");
    }

    /// <summary>Prüft Wiederherstellungskonflikte und die Bestätigung endgültiger Löschungen.</summary>
    [Fact]
    public async Task RecycleBinRejectsConflictingRestoreAndUnconfirmedDelete()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Test", CreatedAt = DateTimeOffset.UtcNow });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Sport" });
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);
        await service.TrashAsync(organizationId, actorId, "Group", groupId, true, CancellationToken.None);
        var entry = Assert.Single(await service.ListAsync(organizationId, CancellationToken.None));
        db.Groups.Add(new Group { GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Sport" });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RestoreAsync(organizationId, actorId, "Group", groupId, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PermanentlyDeleteAsync(organizationId, actorId, entry.RecycleBinEntryId, false, CancellationToken.None));
        Assert.True((await db.Groups.FindAsync(groupId))!.IsDeleted);
        Assert.Single(await service.ListAsync(organizationId, CancellationToken.None));
    }

    /// <summary>Stellt gültige Zuordnungen wieder her und meldet nicht mehr verfügbare Personen.</summary>
    [Fact]
    public async Task RecycleBinRestoresRemainingValidGroupAssignments()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Test", CreatedAt = DateTimeOffset.UtcNow });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active", GroupIds = System.Text.Json.JsonSerializer.Serialize(new[] { groupId }) });
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Testgruppe" });
        db.GroupAssignments.AddRange(
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberId },
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, AdministratorId = actorId });
        await db.SaveChangesAsync();
        var service = new RecycleBinService(db);
        Assert.True(await service.TrashAsync(organizationId, actorId, "Group", groupId, true, CancellationToken.None));
        (await db.Members.SingleAsync()).IsDeleted = true;
        await db.SaveChangesAsync();
        var result = await service.RestoreAsync(organizationId, actorId, "Group", groupId, CancellationToken.None);
        Assert.Single(result!.Warnings);
        var restored = Assert.Single(await db.GroupAssignments.ToListAsync());
        Assert.Equal(actorId, restored.AdministratorId);
        Assert.False((await db.Groups.SingleAsync()).IsDeleted);
    }

    /// <summary>Prüft die bestätigte Dubletten-Korrektur, veraltete Daten und das Änderungsprotokoll.</summary>
    [Fact]
    public async Task DuplicateEmailCorrectionRequiresCurrentConfirmedData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Test", CreatedAt = DateTimeOffset.UtcNow });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Members.AddRange(
            new Member { MemberId = firstId, OrganizationId = organizationId, MemberType = "Person", Status = "Active", PrimaryEmail = "same@example.invalid" },
            new Member { MemberId = secondId, OrganizationId = organizationId, MemberType = "Person", Status = "Active", PrimaryEmail = "SAME@example.invalid" });
        await db.SaveChangesAsync();
        var service = new DataQualityService(db);
        var request = new CorrectDuplicateEmailRequest(secondId, "same@example.invalid", "new@example.invalid", false);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CorrectDuplicateEmailAsync(organizationId, actorId, request, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CorrectDuplicateEmailAsync(organizationId, actorId, request with { Confirmed = true, ExpectedEmail = "stale@example.invalid" }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CorrectDuplicateEmailAsync(organizationId, actorId, request with { Confirmed = true, NewEmail = "same@example.invalid" }, CancellationToken.None));
        Assert.True(await service.CorrectDuplicateEmailAsync(organizationId, actorId, request with { Confirmed = true }, CancellationToken.None));
        Assert.Equal("new@example.invalid", (await db.Members.FindAsync(secondId))!.PrimaryEmail);
        Assert.Equal(2, await db.Members.CountAsync(item => !item.IsDeleted));
        Assert.Equal(actorId, (await db.AuditEntries.SingleAsync()).AdministratorId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CorrectDuplicateEmailAsync(organizationId, actorId, request with { Confirmed = true }, CancellationToken.None));
    }

    /// <summary>Prüft Zeitvergleiche und Sortierung über unterschiedliche UTC-Offsets hinweg.</summary>
    [Fact]
    public async Task TimestampsAreComparedAsUtcInstants()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        db.Organizations.AddRange(
            new Organization { OrganizationId = first, Name = "Erste", CreatedAt = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(2)) },
            new Organization { OrganizationId = second, Name = "Zweite", CreatedAt = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero) });
        db.Users.AddRange(
            new Administrator { Id = Guid.NewGuid(), OrganizationId = first, UserName = "locked", LockoutEnd = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(1)) },
            new Administrator { Id = Guid.NewGuid(), OrganizationId = first, UserName = "unlocked", LockoutEnd = null });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var threshold = new DateTimeOffset(2026, 1, 1, 8, 30, 0, TimeSpan.Zero);
        Assert.Equal([first, second], await db.Organizations.OrderBy(item => item.CreatedAt).Select(item => item.OrganizationId).ToArrayAsync());
        Assert.Equal(second, (await db.Organizations.SingleAsync(item => item.CreatedAt > threshold)).OrganizationId);
        Assert.Equal("locked", (await db.Users.SingleAsync(item => item.LockoutEnd > threshold)).UserName);
        Assert.Null((await db.Users.SingleAsync(item => item.UserName == "unlocked")).LockoutEnd);
    }

    /// <summary>Prüft die exakte Summierung von Geldbeträgen durch SQLite.</summary>
    [Fact]
    public async Task FinancialReportSumsDecimalValues()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var date = new DateOnly(2026, 1, 1);
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Test", CreatedAt = DateTimeOffset.UtcNow });
        db.FinancialAccounts.Add(new FinancialAccount { OrganizationId = organizationId, FinancialAccountId = accountId, Name = "Kasse", AccountType = "Cash", Currency = "EUR" });
        db.FinancialTransactions.AddRange(
            new FinancialTransaction { OrganizationId = organizationId, FinancialAccountId = accountId, TransactionId = Guid.NewGuid(), BookingDate = date, Amount = 0.1m, Currency = "EUR", Direction = "Income", Status = "Booked" },
            new FinancialTransaction { OrganizationId = organizationId, FinancialAccountId = accountId, TransactionId = Guid.NewGuid(), BookingDate = date, Amount = 0.2m, Currency = "EUR", Direction = "Income", Status = "Booked" });
        await db.SaveChangesAsync();

        var report = await new FinanceService(db).ReportAsync(organizationId, date, date, accountId, CancellationToken.None);
        Assert.Equal(new FinancialReportCurrency("EUR", 0.3m, 0m), Assert.Single(report.Currencies));
    }

    /// <summary>Erstellt einen Kontext für die bereits geöffnete Testverbindung.</summary>
    private static WeVereinDbContext CreateDatabase(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
}
