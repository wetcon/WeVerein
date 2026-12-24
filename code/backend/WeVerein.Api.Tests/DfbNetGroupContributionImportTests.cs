using System.Text;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die Ermittlung der initialen Beitragsgruppen je Abteilung aus importierten DFBNet-Daten.</summary>
public sealed class DfbNetGroupContributionImportTests
{
    /// <summary>Setzt bei Abteilungen und Mitgliedszuordnungen die importierte Beitragsgruppe als Startwert.</summary>
    [Fact]
    public async Task ImportDerivesGroupContributionGroupsFromImportedDepartments()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(
            new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            NormalizedUserName = "ADMIN@EXAMPLE.INVALID", Email = "admin@example.invalid",
            NormalizedEmail = "ADMIN@EXAMPLE.INVALID", EmailConfirmed = true
        });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(
            db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var header = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Abteilungseintritt_1;" +
                     "Beitragsbezeichnung_1_1;Abteilung_2;Abteilungseintritt_2;Beitragsbezeichnung_2_1\n";
        var file = Encoding.UTF8.GetBytes(header +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;Fußball;01.01.2024;Erwachsene;Tennis;01.01.2024;Jugend\n");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        await service.ImportAsync(organizationId, actorId, file, new DfbNetImportRequest(preview.Revision!,
        [
            new DfbNetMemberDecision(2, "new",
                [new DfbNetContributionDecision(0, 0, "new", false), new DfbNetContributionDecision(1, 0, "new", false)],
                [new DfbNetDepartmentDecision(0, "new", false), new DfbNetDepartmentDecision(1, "new", false)])
        ]), default);

        var groups = await db.Groups.Where(item => !item.IsMainGroup).OrderBy(item => item.Name).ToListAsync();
        var contributionGroups = await db.ContributionGroups.ToListAsync();
        Assert.All(contributionGroups, item => Assert.Equal("Group", item.Scope));
        var football = groups.Single(item => item.Name == "Fußball");
        var tennis = groups.Single(item => item.Name == "Tennis");
        var adultContribution = contributionGroups.Single(item => item.Name == "Erwachsene");
        var youthContribution = contributionGroups.Single(item => item.Name == "Jugend");
        Assert.Equal(football.GroupId, adultContribution.GroupId);
        Assert.Equal(tennis.GroupId, youthContribution.GroupId);

        var assignments = await db.ContributionGroupAssignments.ToListAsync();
        Assert.Equal(2, assignments.Count);
        Assert.Contains(assignments, item =>
            item.GroupId == football.GroupId &&
            item.ContributionGroupId == adultContribution.ContributionGroupId);
        Assert.Contains(assignments, item =>
            item.GroupId == tennis.GroupId &&
            item.ContributionGroupId == youthContribution.ContributionGroupId);
    }

    /// <summary>Ermittelt die Beitragsgruppe für den Hauptverein einmalig nur aus passenden importierten Beitragsgruppen.</summary>
    [Fact]
    public async Task ImportDerivesMissingMainContributionOnceFromImportedMatchingMainGroup()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(
            new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var mainGroupId = Guid.NewGuid();
        var mainContributionId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            NormalizedUserName = "ADMIN@EXAMPLE.INVALID", Email = "admin@example.invalid",
            NormalizedEmail = "ADMIN@EXAMPLE.INVALID", EmailConfirmed = true
        });
        db.Groups.Add(new Group
        {
            GroupId = mainGroupId, OrganizationId = organizationId, Name = "Hauptverein",
            IsMainGroup = true, ContributionGroupId = mainContributionId
        });
        db.ContributionGroups.Add(new ContributionGroup
        {
            ContributionGroupId = mainContributionId, OrganizationId = organizationId, Name = "Hauptbeitrag",
            AnnualAmount = 120m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main"
        });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(
            db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var header = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Abteilungseintritt_1;" +
                     "Beitragsbezeichnung_1_1;Abteilung_2;Abteilungseintritt_2;Beitragsbezeichnung_2_1\n";
        var file = Encoding.UTF8.GetBytes(header +
            "1;Mia;Passend;01.01.2000;Weg;Ort;12345;Tennis;01.01.2024;Hauptbeitrag;Fußball;01.01.2024;Sonstiges\n" +
            "2;Tom;Anders;01.01.2000;Weg;Ort;12345;Tennis;01.01.2024;Sonstiges;Fußball;01.01.2024;Sonstiges\n");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        var decision1 = new DfbNetMemberDecision(2, "new",
            [
                new DfbNetContributionDecision(0, 0, mainContributionId.ToString(), false),
                new DfbNetContributionDecision(1, 0, "skip", false)
            ],
            [new DfbNetDepartmentDecision(0, "new", false), new DfbNetDepartmentDecision(1, "skip", false)]);
        var decision2 = new DfbNetMemberDecision(3, "new",
            [
                new DfbNetContributionDecision(0, 0, "new", false),
                new DfbNetContributionDecision(1, 0, "skip", false)
            ],
            [new DfbNetDepartmentDecision(0, "new", false), new DfbNetDepartmentDecision(1, "skip", false)]);
        await service.ImportAsync(organizationId, actorId, file,
            new DfbNetImportRequest(preview.Revision!, [decision1, decision2]), default);

        var members = await db.Members.OrderBy(item => item.FirstName).ToListAsync();
        var matchingMember = members.Single(item => item.FirstName == "Mia");
        var otherMember = members.Single(item => item.FirstName == "Tom");
        var mainAssignments = await db.ContributionGroupAssignments
            .Where(item => item.GroupId == mainGroupId).ToListAsync();
        var mainAssignment = Assert.Single(mainAssignments);
        Assert.Equal(matchingMember.MemberId, mainAssignment.MemberId);
        Assert.Equal(mainContributionId, mainAssignment.ContributionGroupId);
        Assert.DoesNotContain(mainAssignments, item => item.MemberId == otherMember.MemberId);
        var otherGroup = await db.Groups.SingleAsync(item => item.Name == "Tennis");
        var otherContribution = await db.ContributionGroupAssignments.SingleAsync(item =>
            item.MemberId == otherMember.MemberId && item.GroupId == otherGroup.GroupId);
        Assert.NotEqual(mainContributionId, otherContribution.ContributionGroupId);

        db.ChangeTracker.Clear();
        var repeatPreview = await service.PreviewAsync(organizationId, actorId, file, default);
        await service.ImportAsync(organizationId, actorId, file, new DfbNetImportRequest(repeatPreview.Revision!,
        [
            new DfbNetMemberDecision(2, matchingMember.MemberId.ToString(),
                [new DfbNetContributionDecision(0, 0, mainContributionId.ToString(), false)],
                [new DfbNetDepartmentDecision(0, otherGroup.GroupId.ToString(), false)]),
            new DfbNetMemberDecision(3, otherMember.MemberId.ToString(),
                [new DfbNetContributionDecision(0, 0, otherContribution.ContributionGroupId.ToString(), false)],
                [new DfbNetDepartmentDecision(0, otherGroup.GroupId.ToString(), false)])
        ]), default);
        Assert.Single(await db.ContributionGroupAssignments.Where(item => item.GroupId == mainGroupId).ToListAsync());
    }
}
