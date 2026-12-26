using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Familienbeitrags-Flagge, Personengrenzen und die Familiengruppen-Auswertung.</summary>
public sealed class FamilyGroupTests
{
    /// <summary>Validiert, speichert und entfernt Familienbeitrag, Personengrenzen und deren Voraussetzungen.</summary>
    [Fact]
    public async Task FamilyContributionAndLimitsAreValidatedStoredAndCleared()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId) = await SeedOrganizationAsync(db);
        var service = new ContributionService(db);

        var mainFamily = await service.CreateGroupAsync(organizationId, actorId,
            new("Familienbeitrag Hauptverein", 120m, "EUR", "FullYear", true, null, "Main", null, true, 2, 3), default);
        Assert.True(mainFamily.IsFamilyContribution);
        Assert.Equal(2, mainFamily.MaxAdults);
        Assert.Equal(3, mainFamily.MaxPersonsUpTo18);
        var stored = await db.ContributionGroups.AsNoTracking().SingleAsync(item =>
            item.ContributionGroupId == mainFamily.ContributionGroupId);
        Assert.True(stored.IsFamilyContribution);
        Assert.Equal(2, stored.MaxAdults);
        Assert.Equal(3, stored.MaxPersonsUpTo18);

        var groupFamily = await service.CreateGroupAsync(organizationId, actorId,
            new("Familienbeitrag Abteilung", 80m, "EUR", "FullYear", true, null, "Group", null, true, 4, null), default);
        Assert.True(groupFamily.IsFamilyContribution);
        Assert.Equal(4, groupFamily.MaxAdults);
        Assert.Null(groupFamily.MaxPersonsUpTo18);

        var normal = await service.CreateGroupAsync(organizationId, actorId,
            new("Normaltarif", 70m, "EUR", "FullYear", true, null, "Main"), default);
        Assert.False(normal.IsFamilyContribution);
        Assert.Null(normal.MaxAdults);

        var cleared = await service.UpdateGroupAsync(organizationId, actorId, mainFamily.ContributionGroupId,
            new("Familienbeitrag Hauptverein", 120m, "EUR", "FullYear", true, null, "Main", null, false, null, null), default);
        Assert.False(cleared!.IsFamilyContribution);
        Assert.Null(cleared.MaxAdults);
        Assert.Null(cleared.MaxPersonsUpTo18);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(organizationId, actorId,
            new("Ohne Flagge", 120m, "EUR", "FullYear", true, null, "Main", null, false, 1, null), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(organizationId, actorId,
            new("Nullbeitrag", 0m, "EUR", "FullYear", true, null, "Main", null, true, null, 1), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(organizationId, actorId,
            new("Negativ", 120m, "EUR", "FullYear", true, null, "Group", null, true, -1, null), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateGroupAsync(organizationId, actorId,
            new("Negativ Kind", 120m, "EUR", "FullYear", true, null, "Group", null, true, null, -1), default));
    }

    /// <summary>Leitet Familiengruppen, Alter, Zusammensetzungs- und Grenzverstöße ohne Datenänderung ab.</summary>
    [Fact]
    public async Task EvaluationDerivesFamilyGroupsAgesCompositionAndLimitsWithoutModifyingData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId) = await SeedOrganizationAsync(db);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var familyMain = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Familienbeitrag",
            AnnualAmount = 100m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main",
            IsFamilyContribution = true, MaxAdults = 2, MaxPersonsUpTo18 = 1
        };
        var familyCompanion = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Freies Familienmitglied",
            AnnualAmount = 0m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main",
            IsFamilyContribution = true
        };
        var normal = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Normaltarif",
            AnnualAmount = 70m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main",
            IsFamilyContribution = false
        };
        db.ContributionGroups.AddRange(familyMain, familyCompanion, normal);

        var father = Member(organizationId, "Vater", "Zahler", 1, new DateOnly(1980, 1, 1));
        var mother = Member(organizationId, "Mutter", "Zahlerin", 2, new DateOnly(1982, 1, 1));
        var spouse = Member(organizationId, "Ehe", "Partner", 3, new DateOnly(1981, 1, 1));
        var partner = Member(organizationId, "Ehe", "Partnerin", 4, new DateOnly(1983, 1, 1));
        var child15 = Member(organizationId, "Kind", "Fünfzehn", 5, today.AddYears(-15));
        var childA = Member(organizationId, "Kind", "Zehn", 6, today.AddYears(-10));
        var childB = Member(organizationId, "Kind", "Zwölf", 7, today.AddYears(-12));
        var daughter25 = Member(organizationId, "Tochter", "Fünfundzwanzig", 8, today.AddYears(-25));
        var senior = Member(organizationId, "Senior", "Doppel", 9, new DateOnly(1970, 1, 1));
        var spouse2 = Member(organizationId, "Senior", "Partner", 10, new DateOnly(1971, 1, 1));
        var company = Member(organizationId, "Firma", "Solo", 11, null);
        company.MemberType = "Company";
        company.CompanyName = "Firma Solo";
        var singlePayer = Member(organizationId, "Einzel", "Zahler", 14, new DateOnly(1985, 1, 1));
        var externalPayer = new ExternalPayer
        {
            ExternalPayerId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Externer Zahler"
        };
        db.ExternalPayers.Add(externalPayer);
        var expired = Member(organizationId, "Alt", "Mitglied", 12, new DateOnly(1990, 1, 1));
        var deleted = Member(organizationId, "Gelöscht", "Mitglied", 13, new DateOnly(1991, 1, 1));
        deleted.IsDeleted = true;
        db.Members.AddRange(father, mother, spouse, partner, child15, childA, childB, daughter25, senior, spouse2, company, singlePayer, expired, deleted);
        db.ContributionPayerAssignments.AddRange(
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = spouse.MemberId, PayerMemberId = father.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = child15.MemberId, PayerMemberId = father.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = daughter25.MemberId, PayerMemberId = father.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = expired.MemberId, PayerMemberId = father.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = partner.MemberId, PayerMemberId = mother.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = childA.MemberId, PayerMemberId = mother.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = childB.MemberId, PayerMemberId = mother.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = spouse2.MemberId, PayerMemberId = senior.MemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = company.MemberId, ExternalPayerId = externalPayer.ExternalPayerId });
        db.ContributionGroupAssignments.AddRange(
            Assignment(organizationId, father.MemberId, familyMain, today.AddYears(-1), null),
            Assignment(organizationId, spouse.MemberId, familyCompanion, today.AddYears(-1), null),
            Assignment(organizationId, child15.MemberId, familyCompanion, today.AddYears(-1), null),
            Assignment(organizationId, daughter25.MemberId, normal, today.AddYears(-1), null),
            Assignment(organizationId, expired.MemberId, familyCompanion, today.AddYears(-2), today.AddDays(-1)),
            Assignment(organizationId, mother.MemberId, familyMain, today.AddYears(-1), null),
            Assignment(organizationId, partner.MemberId, familyCompanion, today.AddYears(-1), null),
            Assignment(organizationId, childA.MemberId, familyCompanion, today.AddYears(-1), null),
            Assignment(organizationId, childB.MemberId, familyCompanion, today.AddYears(-1), null),
            Assignment(organizationId, senior.MemberId, familyMain, today.AddYears(-1), null),
            Assignment(organizationId, spouse2.MemberId, familyMain, today.AddYears(-1), null),
            Assignment(organizationId, company.MemberId, familyCompanion, today.AddYears(-1), null),
            Assignment(organizationId, singlePayer.MemberId, familyMain, today.AddYears(-1), null),
            Assignment(organizationId, deleted.MemberId, familyCompanion, today.AddYears(-1), null));
        await db.SaveChangesAsync();
        var service = new AdministrationService(db, null!, null!);
        var auditCount = await db.AuditEntries.CountAsync();
        var assignmentCount = await db.ContributionGroupAssignments.CountAsync();

        var result = await service.ListFamilyGroupsAsync(organizationId, familyMain.ContributionGroupId, default);

        Assert.NotNull(result);
        Assert.Equal(today, result!.CutoffDate);
        Assert.True(result.IsFamilyContribution);
        Assert.Equal(4, result.FamilyGroups.Count);
        var fatherGroup = Assert.Single(result.FamilyGroups, item => item.PayerMemberId == father.MemberId);
        Assert.Equal(2, fatherGroup.AdultCount);
        Assert.Equal(1, fatherGroup.PersonsUpTo18Count);
        Assert.Empty(fatherGroup.Violations);
        Assert.Equal(3, fatherGroup.Members.Count);
        Assert.Contains(fatherGroup.Members, item => item.MemberId == spouse.MemberId && !item.HasSelectedContribution);
        Assert.DoesNotContain(fatherGroup.Members, item => item.MemberId == daughter25.MemberId);
        Assert.DoesNotContain(fatherGroup.Members, item => item.MemberId == expired.MemberId);
        Assert.DoesNotContain(fatherGroup.Members, item => item.MemberId == deleted.MemberId);
        Assert.Equal(15, fatherGroup.Members.Single(item => item.MemberId == child15.MemberId).Age);
        Assert.Equal("Payer", fatherGroup.Members.Single(item => item.MemberId == father.MemberId).Role);

        var motherGroup = Assert.Single(result.FamilyGroups, item => item.PayerMemberId == mother.MemberId);
        Assert.Equal(2, motherGroup.AdultCount);
        Assert.Equal(2, motherGroup.PersonsUpTo18Count);
        var childViolation = Assert.Single(motherGroup.Violations);
        Assert.Equal("MaxPersonsUpTo18", childViolation.Type);
        Assert.Equal(2, childViolation.ActualCount);
        Assert.Equal(1, childViolation.MaxAllowed);

        var seniorGroup = Assert.Single(result.FamilyGroups, item => item.PayerMemberId == senior.MemberId);
        var compositionViolation = Assert.Single(seniorGroup.Violations);
        Assert.Equal("ContributionComposition", compositionViolation.Type);
        Assert.Equal(2, compositionViolation.ActualCount);
        Assert.Equal(1, compositionViolation.MaxAllowed);

        var singleGroup = Assert.Single(result.FamilyGroups, item => item.PayerMemberId == singlePayer.MemberId);
        var missingMemberViolation = Assert.Single(singleGroup.Violations);
        Assert.Equal("MissingFamilyMember", missingMemberViolation.Type);
        Assert.Equal(1, missingMemberViolation.ActualCount);
        Assert.Null(missingMemberViolation.MaxAllowed);
        Assert.Single(singleGroup.Members);

        var companionResult = await service.ListFamilyGroupsAsync(organizationId, familyCompanion.ContributionGroupId, default);
        Assert.NotNull(companionResult);
        Assert.Equal(3, companionResult!.FamilyGroups.Count);
        Assert.All(companionResult.FamilyGroups, group => Assert.DoesNotContain(group.Violations,
            violation => violation.Type is "MaxAdults" or "MaxPersonsUpTo18"));
        var fatherCompanionGroup = Assert.Single(companionResult.FamilyGroups, item => item.PayerMemberId == father.MemberId);
        Assert.Empty(fatherCompanionGroup.Violations);
        Assert.Contains(fatherCompanionGroup.Members, item => item.MemberId == spouse.MemberId && item.HasSelectedContribution);
        var companyGroup = Assert.Single(companionResult.FamilyGroups, item => item.PayerMemberId == company.MemberId);
        Assert.Equal(1, companyGroup.AdultCount);
        var companyViolation = Assert.Single(companyGroup.Violations);
        Assert.Equal("ContributionComposition", companyViolation.Type);
        Assert.Equal(0, companyViolation.ActualCount);
        Assert.Null(companyGroup.Members.Single().Age);
        Assert.Empty(companyGroup.Members.Single().ContributionGroupNames.Except(["Freies Familienmitglied"]));

        Assert.Equal(auditCount, await db.AuditEntries.CountAsync());
        Assert.Equal(assignmentCount, await db.ContributionGroupAssignments.CountAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListFamilyGroupsAsync(
            organizationId, normal.ContributionGroupId, default));
        Assert.Null(await service.ListFamilyGroupsAsync(organizationId, Guid.NewGuid(), default));
    }

    /// <summary>Erstellt einen verwalteten Kontext für die geöffnete SQLite-Testverbindung.</summary>
    private static WeVereinDbContext CreateDatabase(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);

    /// <summary>Legt eine Organisation mit Zeitzone UTC und ein Administrationskonto an.</summary>
    private static async Task<(Guid OrganizationId, Guid ActorId)> SeedOrganizationAsync(WeVereinDbContext db)
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId, Name = "Testverein", TimeZone = "UTC",
            CreatedAt = DateTimeOffset.UtcNow
        });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid"
        });
        await db.SaveChangesAsync();
        return (organizationId, actorId);
    }

    /// <summary>Erstellt ein Mitglied mit Name, Nummer und optionalem Geburtsdatum.</summary>
    private static Member Member(Guid organizationId, string firstName, string lastName, long memberNumber, DateOnly? birthDate) => new()
    {
        MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person",
        FirstName = firstName, LastName = lastName, MemberNumber = memberNumber, BirthDate = birthDate,
        Status = "Active", EntryDate = new DateOnly(2020, 1, 1)
    };

    /// <summary>Erstellt eine zeitliche Beitragszuordnung für ein Mitglied.</summary>
    private static ContributionGroupAssignment Assignment(
        Guid organizationId, Guid memberId, ContributionGroup group, DateOnly validFrom, DateOnly? validUntil) => new()
    {
        ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId,
        ContributionGroupId = group.ContributionGroupId, ValidFrom = validFrom,
        ValidUntil = validUntil, AnnualAmountAtAssignment = group.AnnualAmount,
        EntryRuleAtAssignment = group.EntryRule, CurrencyAtAssignment = group.Currency
    };
}
