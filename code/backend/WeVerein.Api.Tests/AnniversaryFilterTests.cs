using System.Security.Claims;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeVerein.Api.Tests;

/// <summary>Prüft den Jubilarenfilter der Mitgliederliste und die organisationsgebundenen Jubiläumsstufen.</summary>
public sealed class AnniversaryFilterTests
{
    /// <summary>Filtert Personenmitglieder auf Altersjubiläen im gewählten Jahr anhand der gespeicherten Stufen.</summary>
    [Fact]
    public async Task FiltersBirthdayJubileesBySelectedYear()
    {
        var organizationId = Guid.NewGuid();
        var sixty = Member(organizationId, "Sechzig", birthDate: new DateOnly(1967, 3, 12));
        var notYetSixty = Member(organizationId, "Neunundfünfzig", birthDate: new DateOnly(1968, 5, 1));
        var sixtyFive = Member(organizationId, "Fünfundsechzig", birthDate: new DateOnly(1962, 11, 3));
        var company = Member(organizationId, "Firma", memberType: "Company");
        company.BirthDate = new DateOnly(1967, 1, 1);
        await using var db = CreateDatabase(organizationId, sixty, notYetSixty, sixtyFive, company);
        var controller = CreateMembersController(db, organizationId);

        var response = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 2027, AnniversaryBasis = "Birthday"
        }, default));

        Assert.Equal(2, response.TotalCount);
        Assert.Contains(response.Items, item => item.MemberId == sixty.MemberId);
        Assert.Contains(response.Items, item => item.MemberId == sixtyFive.MemberId);
        Assert.DoesNotContain(response.Items, item => item.MemberId == notYetSixty.MemberId);
        Assert.DoesNotContain(response.Items, item => item.MemberId == company.MemberId);
    }

    /// <summary>Filtert Mitgliedschaftsjubiläen im gewählten Jahr und schließt Mitglieder ohne Eintrittsdatum aus.</summary>
    [Fact]
    public async Task FiltersMembershipJubileesAndSkipsMissingEntryDate()
    {
        var organizationId = Guid.NewGuid();
        var tenYears = Member(organizationId, "Zehn", entryDate: new DateOnly(2017, 4, 18));
        var nineYears = Member(organizationId, "Neun", entryDate: new DateOnly(2018, 1, 10));
        var noEntry = Member(organizationId, "Ohne Eintritt");
        await using var db = CreateDatabase(organizationId, tenYears, nineYears, noEntry);
        var controller = CreateMembersController(db, organizationId);

        var response = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 2027, AnniversaryBasis = "Membership"
        }, default));

        var match = Assert.Single(response.Items);
        Assert.Equal(tenYears.MemberId, match.MemberId);
    }

    /// <summary>Kombiniert Geburtstags- und Mitgliedschaftsjubiläen per Oder und beachtet die Schalter je Basisart.</summary>
    [Fact]
    public async Task CombinesBothBasesAndRespectsDisabledBasis()
    {
        var organizationId = Guid.NewGuid();
        var birthday = Member(organizationId, "Geburtstag", birthDate: new DateOnly(1967, 3, 12));
        var membership = Member(organizationId, "Mitgliedschaft", entryDate: new DateOnly(2017, 1, 9));
        await using var db = CreateDatabase(organizationId, birthday, membership);
        var controller = CreateMembersController(db, organizationId);

        var both = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 2027, AnniversaryBasis = "Both"
        }, default));
        Assert.Equal(2, both.TotalCount);

        db.AnniversaryStages.Add(new AnniversaryStages
        {
            AnniversaryStagesId = Guid.NewGuid(), OrganizationId = organizationId,
            AgeEnabled = false, MembershipYearsEnabled = true
        });
        await db.SaveChangesAsync();

        var membershipOnly = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 2027, AnniversaryBasis = "Birthday"
        }, default));
        Assert.Equal(0, membershipOnly.TotalCount);

        var bothWithDisabledBirthday = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 2027, AnniversaryBasis = "Both"
        }, default));
        var remaining = Assert.Single(bothWithDisabledBirthday.Items);
        Assert.Equal(membership.MemberId, remaining.MemberId);
    }

    /// <summary>Lehnt ungültiges Jahr und ungültige Basisart als Validierungsfehler ab.</summary>
    [Fact]
    public async Task RejectsInvalidAnniversarySelection()
    {
        var organizationId = Guid.NewGuid();
        var member = Member(organizationId, "Anna");
        await using var db = CreateDatabase(organizationId, member);
        var controller = CreateMembersController(db, organizationId);

        var badYear = await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 1800, AnniversaryBasis = "Both"
        }, default);
        var yearErrors = ReadValidationErrors(badYear.Result);
        Assert.Contains(nameof(MemberListQuery.AnniversaryYear), yearErrors.Keys);

        controller.ModelState.Clear();
        var badBasis = await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 2027, AnniversaryBasis = "Unknown"
        }, default);
        var basisErrors = ReadValidationErrors(badBasis.Result);
        Assert.Contains(nameof(MemberListQuery.AnniversaryYear), basisErrors.Keys);
    }

    /// <summary>Verwendet ausschließlich die ausdrücklich gespeicherten Altersstufen statt fester Fünf-Jahres-Abstände.</summary>
    [Fact]
    public async Task FiltersBirthdayJubileesByExplicitStageList()
    {
        var organizationId = Guid.NewGuid();
        var sixty = Member(organizationId, "Sechzig", birthDate: new DateOnly(1967, 3, 12));
        var sixtyFive = Member(organizationId, "Fünfundsechzig", birthDate: new DateOnly(1962, 11, 3));
        await using var db = CreateDatabase(organizationId, sixty, sixtyFive);
        db.AnniversaryStages.Add(new AnniversaryStages
        {
            AnniversaryStagesId = Guid.NewGuid(), OrganizationId = organizationId, AgeStages = "[60,61]"
        });
        await db.SaveChangesAsync();
        var controller = CreateMembersController(db, organizationId);

        var response = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AnniversaryYear = 2027, AnniversaryBasis = "Birthday"
        }, default));

        var match = Assert.Single(response.Items);
        Assert.Equal(sixty.MemberId, match.MemberId);
    }

    /// <summary>Liest und speichert die Jubiläumsstufen einer Organisation als ausdrückliche Stufenlisten.</summary>
    [Fact]
    public async Task ReadsAndUpdatesAnniversaryStagesWithExplicitLists()
    {
        var organizationId = Guid.NewGuid();
        await using var db = CreateOrganizationDatabase(organizationId);
        var controller = CreateAnniversaryController(db, organizationId);

        var initial = Assert.IsType<AnniversaryStagesResponse>(Assert.IsType<OkObjectResult>((await controller.Get(default)).Result).Value);
        Assert.True(initial.AgeEnabled);
        Assert.Equal([30, 35, 40], initial.AgeStages.Take(3));
        Assert.True(initial.MembershipYearsEnabled);
        Assert.Equal([10, 15, 20], initial.MembershipYearStages.Take(3));

        var update = await controller.Update(new AnniversaryStagesRequest
        {
            AgeStages = [40, 50, 65], AgeEnabled = false, MembershipYearStages = [20, 22, 30], MembershipYearsEnabled = true
        }, default);
        var saved = Assert.IsType<AnniversaryStagesResponse>(Assert.IsType<OkObjectResult>(update.Result).Value);
        Assert.False(saved.AgeEnabled);
        Assert.Equal([40, 50, 65], saved.AgeStages);
        Assert.True(saved.MembershipYearsEnabled);
        Assert.Equal([20, 22, 30], saved.MembershipYearStages);
        Assert.Contains(await db.AuditEntries.ToListAsync(), item =>
            item.OrganizationId == organizationId && item.Action == "AnniversaryStagesUpdated");
    }

    /// <summary>Lehnt leere, nicht aufsteigende, doppelte oder außerhalb des Bereichs liegende Stufenlisten ab.</summary>
    [Fact]
    public async Task RejectsInvalidAnniversaryStages()
    {
        var organizationId = Guid.NewGuid();
        await using var db = CreateOrganizationDatabase(organizationId);
        var controller = CreateAnniversaryController(db, organizationId);

        var emptyAndDuplicate = await controller.Update(new AnniversaryStagesRequest
        {
            AgeStages = [], MembershipYearStages = [10, 10]
        }, default);
        var emptyErrors = ReadValidationErrors(emptyAndDuplicate.Result);
        Assert.Contains(nameof(AnniversaryStagesRequest.AgeStages), emptyErrors.Keys);
        Assert.Contains(nameof(AnniversaryStagesRequest.MembershipYearStages), emptyErrors.Keys);

        controller.ModelState.Clear();
        var outOfRange = await controller.Update(new AnniversaryStagesRequest
        {
            AgeStages = [30, 151], MembershipYearStages = [0]
        }, default);
        var rangeErrors = ReadValidationErrors(outOfRange.Result);
        Assert.Contains(nameof(AnniversaryStagesRequest.AgeStages), rangeErrors.Keys);
        Assert.Contains(nameof(AnniversaryStagesRequest.MembershipYearStages), rangeErrors.Keys);

        controller.ModelState.Clear();
        var descending = await controller.Update(new AnniversaryStagesRequest
        {
            AgeStages = [40, 30], MembershipYearStages = [20, 10]
        }, default);
        var orderErrors = ReadValidationErrors(descending.Result);
        Assert.Contains(nameof(AnniversaryStagesRequest.AgeStages), orderErrors.Keys);
        Assert.Contains(nameof(AnniversaryStagesRequest.MembershipYearStages), orderErrors.Keys);
    }

    /// <summary>Übernimmt bestehende Mindestwerte bei der Migration als aufsteigende Stufenlisten.</summary>
    [Fact]
    public async Task MigrationConvertsExistingMinimumsIntoStageLists()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options;
        await using var db = new WeVereinDbContext(options);
        await db.Database.GetService<IMigrator>().MigrateAsync("20261230144024_AddMemberCalendarSubscription");
        var organizationId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "AnniversaryStages" ("AnniversaryStagesId", "OrganizationId", "AgeMinimum", "AgeEnabled", "MembershipYearMinimum", "MembershipYearsEnabled")
            VALUES ({Guid.NewGuid()}, {organizationId}, 40, 0, 20, 1)
            """);

        await db.Database.GetService<IMigrator>().MigrateAsync();
        db.ChangeTracker.Clear();
        var stages = await db.AnniversaryStages.SingleAsync(item => item.OrganizationId == organizationId);
        Assert.Equal([40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95, 100, 105, 110, 115, 120, 125, 130, 135, 140, 145, 150],
            JsonSerializer.Deserialize<int[]>(stages.AgeStages) ?? []);
        Assert.Equal([20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95, 100],
            JsonSerializer.Deserialize<int[]>(stages.MembershipYearStages) ?? []);
        Assert.False(stages.AgeEnabled);
        Assert.True(stages.MembershipYearsEnabled);
    }

    /// <summary>Legt ein Mitglied mit optionalem Geburts- und Eintrittsdatum an.</summary>
    private static Member Member(
        Guid organizationId, string firstName, string memberType = "Person",
        DateOnly? birthDate = null, DateOnly? entryDate = null) =>
        new()
        {
            MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = memberType,
            FirstName = firstName, LastName = "Test", Status = "Active",
            BirthDate = birthDate, EntryDate = entryDate
        };

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank mit Mitgliedern und Organisation.</summary>
    private static WeVereinDbContext CreateDatabase(Guid organizationId, params Member[] members)
    {
        var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Members.AddRange(members);
        db.SaveChanges();
        return db;
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank mit Organisation und Berechtigungen.</summary>
    private static WeVereinDbContext CreateOrganizationDatabase(Guid organizationId)
    {
        var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.SaveChanges();
        return db;
    }

    /// <summary>Erstellt einen Mitglieder-Controller für die angegebene Organisation.</summary>
    private static MembersController CreateMembersController(WeVereinDbContext db, Guid organizationId)
    {
        var controller = new MembersController(db, new MemberXmlExportService(db));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = CreateHttpContext(organizationId, ["members.read"])
        };
        return controller;
    }

    /// <summary>Erstellt einen Controller für die Jubiläumsstufen-Verwaltung.</summary>
    private static AnniversaryStagesController CreateAnniversaryController(WeVereinDbContext db, Guid organizationId)
    {
        var controller = new AnniversaryStagesController(db);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = CreateHttpContext(organizationId, ["members.read", "members.write"])
        };
        return controller;
    }

    /// <summary>Erstellt einen angemeldeten HTTP-Kontext mit der Organisationskennung und Berechtigungen.</summary>
    private static DefaultHttpContext CreateHttpContext(Guid organizationId, string[] permissions)
    {
        var claims = new List<Claim>
        {
            new("organization_id", organizationId.ToString()),
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())
        };
        claims.AddRange(permissions.Select(permission => new Claim("permission", permission)));
        var identity = new ClaimsIdentity(claims, "test");
        return new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
    }

    /// <summary>Liest die Mitgliederliste-Antwort aus dem Ergebnis.</summary>
    private static MemberListResponse ReadResponse(ActionResult<MemberListResponse> result) =>
        Assert.IsType<MemberListResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);

    /// <summary>Extrahiert die Feldfehler aus einer Validierungsantwort.</summary>
    private static IDictionary<string, string[]> ReadValidationErrors(IActionResult? result)
    {
        var objectResult = Assert.IsType<ObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        return problem.Errors;
    }
}
