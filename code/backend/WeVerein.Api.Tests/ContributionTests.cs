using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Beitragszuordnungen und Zahlerregeln gegen eine isolierte SQLite-Datenbank.</summary>
public sealed class ContributionTests
{
    /// <summary>Prüft mehrere Gruppen, Eintrittsregeln und den auf das nächste Jahr geplanten Wechsel.</summary>
    [Fact]
    public async Task AssignmentsSupportMultipleGroupsAndScheduledChanges()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var service = new ContributionService(db);
        var first = await service.CreateGroupAsync(organizationId, actorId, new("Erwachsene", 120m, "EUR", "FullYear", true), default);
        var second = await service.CreateGroupAsync(organizationId, actorId, new("Abteilung", 60m, "EUR", "MonthlyProrated", true), default);
        var replacement = await service.CreateGroupAsync(organizationId, actorId, new("Jugend", 48m, "EUR", "NextYear", true), default);
        var inactive = await service.CreateGroupAsync(organizationId, actorId, new("Inaktiv", 1m, "EUR", "FullYear", false), default);

        await service.AssignAsync(organizationId, actorId, memberIds[0], first.ContributionGroupId, null, default);
        await service.AssignAsync(organizationId, actorId, memberIds[0], second.ContributionGroupId, null, default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(organizationId, actorId, memberIds[0], inactive.ContributionGroupId, null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AssignAsync(organizationId, actorId, memberIds[0], first.ContributionGroupId, null, default));
        var changed = await service.ChangeAsync(organizationId, actorId, memberIds[0], first.ContributionGroupId, replacement.ContributionGroupId, null, default);
        Assert.NotNull(changed);
        Assert.Equal(new DateOnly(DateTime.UtcNow.Year + 1, 1, 1), changed.ValidFrom);
        Assert.Equal(48m, changed.FirstYearAmount);
        var assignments = (await service.ListAssignmentsAsync(organizationId, memberIds[0], default))!;
        Assert.Equal(3, assignments.Count);
        Assert.Equal(changed.ValidFrom.AddDays(-1), assignments.Single(item => item.ContributionGroupId == first.ContributionGroupId).ValidUntil);

        await service.UpdateGroupAsync(organizationId, actorId, replacement.ContributionGroupId, new("Jugend", 96m, "EUR", "FullYear", true), default);
        Assert.Equal(48m, (await service.ListAssignmentsAsync(organizationId, memberIds[0], default))!.Single(item => item.ContributionGroupId == replacement.ContributionGroupId).FirstYearAmount);
    }

    /// <summary>Prüft die lückenlose Altersstaffelung und die Beitragsberechnung nach dem Alter am Jahresanfang.</summary>
    [Fact]
    public async Task AgeTiersRequireCompleteCoverageAndResolveAmountByAge()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var members = await db.Members.Where(item => memberIds.Contains(item.MemberId)).ToListAsync();
        var youngMember = members.Single(item => item.MemberId == memberIds[0]);
        var adultMember = members.Single(item => item.MemberId == memberIds[1]);
        youngMember.BirthDate = new DateOnly(2015, 6, 1);
        adultMember.BirthDate = new DateOnly(1990, 1, 1);
        await db.SaveChangesAsync();
        var service = new ContributionService(db);
        var tiers = new[]
        {
            new ContributionAgeTierRequest(0, 15, 60m),
            new ContributionAgeTierRequest(16, 17, 80m),
            new ContributionAgeTierRequest(18, null, 120m)
        };

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(organizationId, actorId,
            new("Lücke", 120m, "EUR", "FullYear", true, [new ContributionAgeTierRequest(0, 15, 60m), new ContributionAgeTierRequest(17, null, 120m)]), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(organizationId, actorId,
            new("Ohne Ende", 120m, "EUR", "FullYear", true, [new ContributionAgeTierRequest(0, 15, 60m)]), default));

        var group = await service.CreateGroupAsync(organizationId, actorId,
            new("Staffel", 120m, "EUR", "FullYear", true, tiers), default);
        Assert.Equal([0, 16, 18], group.AgeTiers!.Select(item => item.AgeFrom).ToArray());
        var young = await service.AssignAsync(organizationId, actorId, youngMember.MemberId, group.ContributionGroupId, null, default);
        var adult = await service.AssignAsync(organizationId, actorId, adultMember.MemberId, group.ContributionGroupId, null, default);
        var withoutBirthDate = await service.AssignAsync(organizationId, actorId, memberIds[2], group.ContributionGroupId, null, default);
        Assert.Equal(60m, young!.FirstYearAmount);
        Assert.Equal(120m, adult!.FirstYearAmount);
        Assert.Equal(120m, withoutBirthDate!.FirstYearAmount);
        Assert.Equal(10, ContributionService.AgeOnJanuaryFirst(new DateOnly(2015, 6, 1), 2026));
        Assert.Equal(36, ContributionService.AgeOnJanuaryFirst(new DateOnly(1990, 1, 1), 2026));
    }

    /// <summary>Erlaubt das Löschen unreferenzierter Gruppen und erhält Gruppen mit Mitgliedszuordnungen.</summary>
    [Fact]
    public async Task DeleteGroupRequiresNoMemberAssignments()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var service = new ContributionService(db);
        var unused = await service.CreateGroupAsync(organizationId, actorId, new("Ohne Zuordnung", 120m, "EUR", "FullYear", true), default);
        var assigned = await service.CreateGroupAsync(organizationId, actorId, new("Mit Zuordnung", 120m, "EUR", "FullYear", true), default);
        await service.AssignAsync(organizationId, actorId, memberIds[0], assigned.ContributionGroupId, null, default);

        Assert.True(await service.DeleteGroupAsync(organizationId, actorId, unused.ContributionGroupId, default));
        Assert.DoesNotContain(await service.ListGroupsAsync(organizationId, default), item => item.ContributionGroupId == unused.ContributionGroupId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteGroupAsync(organizationId, actorId, assigned.ContributionGroupId, default));
        Assert.Contains(await service.ListGroupsAsync(organizationId, default), item => item.ContributionGroupId == assigned.ContributionGroupId);
    }

    /// <summary>Hält einen offenen Importbetrag bis zur Nachbearbeitung von einem echten Nullbetrag getrennt.</summary>
    [Fact]
    public async Task IncompleteImportAssignmentRemainsOpenUntilGroupIsCompleted()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var groupId = Guid.NewGuid();
        db.ContributionGroups.Add(new ContributionGroup
        {
            ContributionGroupId = groupId, OrganizationId = organizationId, Name = "Import",
            AnnualAmount = null, Currency = "EUR", EntryRule = "FullYear", IsActive = false
        });
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = memberIds[0], ContributionGroupId = groupId, ValidFrom = new DateOnly(2026, 7, 1),
            AnnualAmountAtAssignment = null, EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR"
        });
        await db.SaveChangesAsync();
        var service = new ContributionService(db);

        Assert.Null(Assert.Single(await service.ListGroupsAsync(organizationId, default)).AnnualAmount);
        Assert.Null(Assert.Single((await service.ListAssignmentsAsync(organizationId, memberIds[0], default))!).FirstYearAmount);
        await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(organizationId, actorId, memberIds[1], groupId, null, default));

        await service.UpdateGroupAsync(organizationId, actorId, groupId, new("Import", 120m, "EUR", "MonthlyProrated", true), default);
        Assert.Equal(60m, Assert.Single((await service.ListAssignmentsAsync(organizationId, memberIds[0], default))!).FirstYearAmount);
        await service.UpdateGroupAsync(organizationId, actorId, groupId, new("Import", 240m, "EUR", "FullYear", true), default);
        Assert.Equal(60m, Assert.Single((await service.ListAssignmentsAsync(organizationId, memberIds[0], default))!).FirstYearAmount);
    }

    /// <summary>Prüft Geltungsbereich, Standardwert und Validierung von Beitragsgruppen.</summary>
    [Fact]
    public async Task ContributionGroupScopeIsValidatedAndCanBeChanged()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, _) = await SeedAsync(db);
        var service = new ContributionService(db);
        var mainGroup = await service.CreateGroupAsync(
            organizationId, actorId, new("Hauptbeitrag", 100m, "EUR", "FullYear", true), default);
        Assert.Equal("Main", mainGroup.Scope);
        var departmentGroup = await service.CreateGroupAsync(
            organizationId, actorId, new("Gruppenbeitrag", 50m, "EUR", "FullYear", true, null, "Group"), default);
        Assert.Equal("Group", departmentGroup.Scope);
        Assert.False(departmentGroup.IsMandatory);
        var mandatoryGroup = await service.CreateGroupAsync(
            organizationId, actorId, new("Pflichtbeitrag", 50m, "EUR", "FullYear", true, null, "Group", true), default);
        Assert.True(mandatoryGroup.IsMandatory);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(
            organizationId, actorId, new("Ungültig", 10m, "EUR", "FullYear", true, null, "Other"), default));
        var updated = await service.UpdateGroupAsync(
            organizationId, actorId, mainGroup.ContributionGroupId,
            new("Hauptbeitrag", 100m, "EUR", "FullYear", true, null, "Group", true), default);
        Assert.Equal("Group", updated!.Scope);
        Assert.True(updated.IsMandatory);
        var mainAgain = await service.UpdateGroupAsync(
            organizationId, actorId, mainGroup.ContributionGroupId,
            new("Hauptbeitrag", 100m, "EUR", "FullYear", true, null, "Main"), default);
        Assert.False(mainAgain!.IsMandatory);
    }

    /// <summary>Verlangt bei Gruppenbeiträgen eine gewählte Gruppe oder Abteilung und speichert die Zuordnung.</summary>
    [Fact]
    public async Task GroupContributionRequiresSelectedDepartmentOrGroup()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var department = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Fußball", IsActive = true
        };
        db.Groups.Add(department);
        await db.SaveChangesAsync();
        var service = new ContributionService(db);
        var departmentFee = await service.CreateGroupAsync(organizationId, actorId,
            new("Abteilungsbeitrag", 60m, "EUR", "FullYear", true, null, "Group"), default);
        var mainFee = await service.CreateGroupAsync(organizationId, actorId,
            new("Hauptbeitrag", 100m, "EUR", "FullYear", true, null, "Main"), default);

        await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(
            organizationId, actorId, memberIds[0], departmentFee.ContributionGroupId, null, default));
        var assigned = await service.AssignAsync(
            organizationId, actorId, memberIds[0], departmentFee.ContributionGroupId, department.GroupId, default);
        Assert.NotNull(assigned);
        Assert.Equal(department.GroupId, assigned!.DepartmentGroupId);
        Assert.Equal("Fußball", assigned.DepartmentGroupName);
        var stored = await db.ContributionGroupAssignments.SingleAsync(item =>
            item.MemberId == memberIds[0] && item.ContributionGroupId == departmentFee.ContributionGroupId);
        Assert.Equal(department.GroupId, stored.GroupId);

        var mainAssignment = await service.AssignAsync(
            organizationId, actorId, memberIds[1], mainFee.ContributionGroupId, null, default);
        Assert.NotNull(mainAssignment);
        Assert.Null(mainAssignment!.DepartmentGroupId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateGroupAsync(
            organizationId, actorId, mainFee.ContributionGroupId,
            new("Hauptbeitrag", 100m, "EUR", "FullYear", true, null, "Group"), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAsync(
            organizationId, actorId, memberIds[1], mainFee.ContributionGroupId,
            departmentFee.ContributionGroupId, null, default));
        var changed = await service.ChangeAsync(
            organizationId, actorId, memberIds[1], mainFee.ContributionGroupId,
            departmentFee.ContributionGroupId, department.GroupId, default);
        Assert.Equal(department.GroupId, changed!.DepartmentGroupId);
    }

    /// <summary>Erlaubt das Aktivieren einer bereits als Gruppenbeitrag geführten Beitragsgruppe trotz alter ungruppierter Zuordnung.</summary>
    [Fact]
    public async Task ExistingGroupContributionCanBeActivatedWithLegacyUngroupedAssignment()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var service = new ContributionService(db);
        var group = await service.CreateGroupAsync(organizationId, actorId,
            new("Fö Aktiv", 70m, "EUR", "FullYear", false, null, "Group"), default);
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberIds[0],
            ContributionGroupId = group.ContributionGroupId,
            GroupId = null,
            ValidFrom = new DateOnly(2015, 1, 1),
            AnnualAmountAtAssignment = 70m,
            EntryRuleAtAssignment = "FullYear",
            CurrencyAtAssignment = "EUR"
        });
        await db.SaveChangesAsync();

        var updated = await service.UpdateGroupAsync(organizationId, actorId, group.ContributionGroupId,
            new("Fö Aktiv", 70m, "EUR", "FullYear", true, null, "Group"), default);

        Assert.True(updated!.IsActive);
        Assert.Equal("Group", updated.Scope);
    }

    /// <summary>Verhindert das Löschen von Gruppen mit Standardbeitrag oder zugeordneten Mitgliedsbeiträgen.</summary>
    [Fact]
    public async Task GroupWithAssignedContributionsCannotBeDeleted()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var service = new ContributionService(db);
        var departmentFee = await service.CreateGroupAsync(organizationId, actorId,
            new("Abteilungsbeitrag", 60m, "EUR", "FullYear", true, null, "Group"), default);
        var department = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Fußball", IsActive = true,
            ContributionGroupId = departmentFee.ContributionGroupId
        };
        db.Groups.Add(department);
        await db.SaveChangesAsync();
        var recycleBin = new RecycleBinService(db);

        var defaultContributionConflict = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recycleBin.TrashAsync(organizationId, actorId, "Group", department.GroupId, true, default));
        Assert.Contains("Beiträge", defaultContributionConflict.Message);
        var contributionGroupConflict = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.DeleteGroupAsync(organizationId, actorId, departmentFee.ContributionGroupId, default));
        Assert.Contains("Gruppe als Beitrag", contributionGroupConflict.Message);
        department.ContributionGroupId = null;
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = memberIds[0], GroupId = department.GroupId,
            ContributionGroupId = departmentFee.ContributionGroupId,
            ValidFrom = new DateOnly(2026, 1, 1), AnnualAmountAtAssignment = 60m,
            EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR"
        });
        await db.SaveChangesAsync();
        var memberContributionConflict = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recycleBin.TrashAsync(organizationId, actorId, "Group", department.GroupId, true, default));
        Assert.Contains("Beiträge", memberContributionConflict.Message);
        db.ContributionGroupAssignments.RemoveRange(await db.ContributionGroupAssignments.ToListAsync());
        await db.SaveChangesAsync();
        Assert.True(await recycleBin.TrashAsync(organizationId, actorId, "Group", department.GroupId, true, default));
        var entry = await db.RecycleBinEntries.SingleAsync(item =>
            item.OrganizationId == organizationId && item.EntityType == "Group" && item.EntityId == department.GroupId);
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = memberIds[0], GroupId = department.GroupId,
            ContributionGroupId = departmentFee.ContributionGroupId,
            ValidFrom = new DateOnly(2026, 1, 1), AnnualAmountAtAssignment = 60m,
            EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR"
        });
        await db.SaveChangesAsync();
        var permanentConflict = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recycleBin.PermanentlyDeleteAsync(organizationId, actorId, entry.RecycleBinEntryId, true, default));
        Assert.Contains("Beiträge", permanentConflict.Message);
        Assert.Contains(await db.Groups.AsNoTracking().ToListAsync(), item => item.GroupId == department.GroupId);
    }

    /// <summary>Prüft die kalkulierten Eintrittsbeiträge und die kaufmännische Centrundung.</summary>
    [Theory]
    [InlineData("FullYear", 12, 100, 100)]
    [InlineData("MonthlyProrated", 12, 100, 8.33)]
    [InlineData("MonthlyProrated", 7, 0.01, 0.01)]
    [InlineData("NextYear", 1, 100, 0)]
    public void FirstYearUsesConfiguredEntryRule(string rule, int month, double amount, double expected) =>
        Assert.Equal(decimal.Round((decimal)expected, 2), ContributionService.FirstYearAmount((decimal)amount, rule, new DateOnly(2026, month, 15)));

    /// <summary>Verhindert vereinsfremde Zahler, Zahlungsketten und das Löschen referenzierter Zahler.</summary>
    [Fact]
    public async Task PayersEnforceOrganizationAndPreventChains()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var service = new ContributionService(db);
        var foreignId = Guid.NewGuid();
        var foreignOrganization = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = foreignOrganization, Name = "Fremd" });
        db.Members.Add(new Member { OrganizationId = foreignOrganization, MemberId = foreignId, MemberType = "Person", Status = "Active" });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => service.SetPayerAsync(organizationId, actorId, memberIds[0], new(foreignId, null), default));
        await service.SetPayerAsync(organizationId, actorId, memberIds[0], new(memberIds[1], null), default);
        await Assert.ThrowsAsync<ContributionPayerConflictException>(() => service.SetPayerAsync(organizationId, actorId, memberIds[1], new(memberIds[2], null), default));
        await Assert.ThrowsAsync<ContributionPayerConflictException>(() => service.SetPayerAsync(organizationId, actorId, memberIds[2], new(memberIds[0], null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new RecycleBinService(db).TrashAsync(organizationId, actorId, "Member", memberIds[1], true, default));

        var external = await service.CreateExternalPayerAsync(organizationId, actorId, new("Externer Zahler", null, null, null), default);
        var payer = await service.SetPayerAsync(organizationId, actorId, memberIds[0], new(null, external.ExternalPayerId), default);
        Assert.Equal(external.ExternalPayerId, payer!.ExternalPayerId);
        var self = await service.SetPayerAsync(organizationId, actorId, memberIds[0], new(null, null), default);
        Assert.Null(self!.PayerMemberId);
        Assert.Null(self.ExternalPayerId);
    }

    /// <summary>Verhindert das Löschen eines Mitglieds, das als Zahler für andere Mitglieder auftritt.</summary>
    [Fact]
    public async Task DeletingMemberPayingForOthersIsRejected()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var service = new ContributionService(db);
        await service.SetPayerAsync(organizationId, actorId, memberIds[0], new(memberIds[1], null), default);
        var recycleBin = new RecycleBinService(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recycleBin.DeleteMemberAsync(organizationId, actorId, memberIds[1], true, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recycleBin.TrashAsync(organizationId, actorId, "Member", memberIds[1], true, default));
        Assert.NotNull(await db.Members.SingleOrDefaultAsync(item => item.MemberId == memberIds[1]));
        db.Members.Single(item => item.MemberId == memberIds[2]).PaysForOthers = true;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recycleBin.DeleteMemberAsync(organizationId, actorId, memberIds[2], true, default));
        Assert.NotNull(await db.Members.SingleOrDefaultAsync(item => item.MemberId == memberIds[2]));
    }

    /// <summary>Erstellt einen Kontext für die bereits geöffnete SQLite-Testverbindung.</summary>
    private static WeVereinDbContext CreateDatabase(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);

    /// <summary>Erstellt einen Verein, einen Administrator und drei Mitglieder für die fachlichen Prüfungen.</summary>
    private static async Task<(Guid OrganizationId, Guid ActorId, Guid[] Members)> SeedAsync(WeVereinDbContext db)
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var members = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Test" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Members.AddRange(members.Select(id => new Member { OrganizationId = organizationId, MemberId = id, MemberType = "Person", Status = "Active" }));
        await db.SaveChangesAsync();
        return (organizationId, actorId, members);
    }
}
