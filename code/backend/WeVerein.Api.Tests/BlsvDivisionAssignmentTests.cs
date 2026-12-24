using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft CSV-Import, Wortabgleich, manuelle Zuordnung und Rechte der BLSV-Zuordnung.</summary>
public sealed class BlsvDivisionAssignmentTests
{
    /// <summary>Liest BOM, beliebige Spaltenreihenfolge und Zusatzspalten und normalisiert SFV-Nummern.</summary>
    [Fact]
    public async Task ImportParsesCsvAndAutoAssignsOnlyUniqueGroups()
    {
        await using var fixture = await Fixture.CreateAsync();
        var soccer = fixture.AddGroup("Fußball Jugend", null);
        var tennis = fixture.AddGroup("Tischtennis", "99");
        var unclear = fixture.AddGroup("Kampf Sport", null);
        var open = fixture.AddGroup("Förderverein", null);
        await fixture.Db.SaveChangesAsync();
        var csv = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(
            "SFV-Nummer;Zusatz;Fachsportart im Sportverband;Sportart/Disziplin\r\n" +
            "9;x;Fußball;Fußball\r\n" +
            "32;x;Tennis;Tennis\r\n" +
            "01;x;Badminton;Kampf\r\n" +
            "02;x;Badminton;Sport\r\n" +
            "\r\n")).ToArray();

        var result = await fixture.Service.ImportAsync(
            fixture.OrganizationId, fixture.ActorId, "liste.csv", csv, CancellationToken.None);

        Assert.Equal(4, result.Import!.RowCount);
        Assert.Equal(4, result.Entries.Count);
        Assert.Equal("09", result.Entries.Single(item => item.SportName == "Fußball").DivisionCode);
        Assert.Equal("09", fixture.Db.Groups.Single(item => item.GroupId == soccer.GroupId).SportDivisionCode);
        Assert.Equal("99", fixture.Db.Groups.Single(item => item.GroupId == tennis.GroupId).SportDivisionCode);
        Assert.Null(fixture.Db.Groups.Single(item => item.GroupId == unclear.GroupId).SportDivisionCode);
        Assert.Null(fixture.Db.Groups.Single(item => item.GroupId == open.GroupId).SportDivisionCode);
        Assert.Equal("AlreadyAssigned", result.Report.Single(item => item.GroupId == tennis.GroupId).Status);
        Assert.Equal("AutoAssigned", result.Report.Single(item => item.GroupId == soccer.GroupId).Status);
        Assert.Equal("Ambiguous", result.Report.Single(item => item.GroupId == unclear.GroupId).Status);
        Assert.Equal(2, result.Report.Single(item => item.GroupId == unclear.GroupId).Candidates.Count);
        Assert.Equal("Unmatched", result.Report.Single(item => item.GroupId == open.GroupId).Status);
        Assert.Equal(new BlsvAssignmentSummaryResponse(4, 1, 1, 1, 1, 0), result.Summary);
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "BlsvDivisionListImported"
            && item.ChangeSummary!.Contains("liste.csv") && item.ChangeSummary.Contains("4"));
    }

    /// <summary>Lehnt ungültige Dateien vollständig ab, ohne den bisherigen Import oder Gruppen zu verändern.</summary>
    [Fact]
    public async Task InvalidImportKeepsPreviousStateAndNamesRowsOrColumns()
    {
        await using var fixture = await Fixture.CreateAsync();
        var group = fixture.AddGroup("Fußball", null);
        await fixture.Db.SaveChangesAsync();
        var valid = Encoding.UTF8.GetBytes("Sportart/Disziplin;Fachsportart im Sportverband;SFV-Nummer\nFußball;Fußball;9\n");
        await fixture.Service.ImportAsync(fixture.OrganizationId, fixture.ActorId, "alt.csv", valid, default);

        var missingColumn = Encoding.UTF8.GetBytes("Sportart/Disziplin;SFV-Nummer\nFußball;9\n");
        var missing = await Assert.ThrowsAsync<BlsvDivisionImportException>(() =>
            fixture.Service.ImportAsync(fixture.OrganizationId, fixture.ActorId, "neu.csv", missingColumn, default));
        Assert.Contains("Fachsportart im Sportverband", missing.Message);

        var invalidRows = Encoding.UTF8.GetBytes(
            "Sportart/Disziplin;Fachsportart im Sportverband;SFV-Nummer\n" +
            "Handball;Handball;12\n" +
            "Leer;;07\n" +
            "Tennis;Tennis;ABC\n");
        var invalid = await Assert.ThrowsAsync<BlsvDivisionImportException>(() =>
            fixture.Service.ImportAsync(fixture.OrganizationId, fixture.ActorId, "neu.csv", invalidRows, default));
        Assert.Contains("Zeile 3", invalid.Message);
        Assert.Contains("Zeile 4", invalid.Message);

        var current = await fixture.Service.GetAssignmentAsync(fixture.OrganizationId, default);
        Assert.Equal("alt.csv", current.Import!.FileName);
        Assert.Single(current.Entries);
        Assert.Equal("09", fixture.Db.Groups.Single(item => item.GroupId == group.GroupId).SportDivisionCode);
    }

    /// <summary>Bevorzugt den längsten eigenständigen Treffer und nutzt Normalisierung inklusive Bindestrichgrenzen.</summary>
    [Fact]
    public async Task MatchUsesLongestWholeWordSequenceAndNormalization()
    {
        await using var fixture = await Fixture.CreateAsync();
        var parentChild = fixture.AddGroup("Eltern-Kind-Turnen", null);
        var paddle = fixture.AddGroup("Padel-Tennis", null);
        var soccer = fixture.AddGroup("Fußball", null);
        var hockey = fixture.AddGroup("Eishockey", null);
        await fixture.Db.SaveChangesAsync();
        var csv = Encoding.UTF8.GetBytes(
            "Sportart/Disziplin;Fachsportart im Sportverband;SFV-Nummer\n" +
            "Turnen;Turnen;34\n" +
            "Tennis;Tennis;32\n" +
            "Padel-Tennis;Tennis;32\n" +
            "Fussball;Fußball;09\n" +
            "Eis;Eissport;07\n" +
            "Eishockey;Eissport;07\n");
        var result = await fixture.Service.ImportAsync(fixture.OrganizationId, fixture.ActorId, "liste.csv", csv, default);
        Assert.Equal("34", fixture.Db.Groups.Single(item => item.GroupId == parentChild.GroupId).SportDivisionCode);
        Assert.Equal("32", fixture.Db.Groups.Single(item => item.GroupId == paddle.GroupId).SportDivisionCode);
        Assert.Equal("09", fixture.Db.Groups.Single(item => item.GroupId == soccer.GroupId).SportDivisionCode);
        Assert.Equal("07", fixture.Db.Groups.Single(item => item.GroupId == hockey.GroupId).SportDivisionCode);
        Assert.Equal("Padel-Tennis", result.Report.Single(item => item.GroupId == paddle.GroupId).MatchedSportName);
    }

    /// <summary>Speichert eine manuelle Zuordnung und verweigert Hauptverein, fremde und inaktive Gruppen.</summary>
    [Fact]
    public async Task ManualAssignmentUpdatesGroupAndRejectsProtectedGroups()
    {
        await using var fixture = await Fixture.CreateAsync();
        var group = fixture.AddGroup("Förderverein", null);
        var main = fixture.AddGroup("Hauptverein", null, isMain: true);
        var inactive = fixture.AddGroup("Inaktiv", null, active: false);
        await fixture.Db.SaveChangesAsync();
        var csv = Encoding.UTF8.GetBytes("Sportart/Disziplin;Fachsportart im Sportverband;SFV-Nummer\nHandball;Handball;12\n");
        var imported = await fixture.Service.ImportAsync(fixture.OrganizationId, fixture.ActorId, "liste.csv", csv, default);
        var entry = Assert.Single(imported.Entries);

        var result = await fixture.Service.AssignManualAsync(
            fixture.OrganizationId, fixture.ActorId, group.GroupId, entry.EntryId, default);
        Assert.Equal("12", fixture.Db.Groups.Single(item => item.GroupId == group.GroupId).SportDivisionCode);
        var row = result.Report.Single(item => item.GroupId == group.GroupId);
        Assert.Equal("ManuallyAssigned", row.Status);
        Assert.Equal("Handball", row.MatchedSportName);
        Assert.Equal("12", row.MatchedDivisionCode);
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "BlsvGroupDivisionAssigned"
            && item.EntityId == group.GroupId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.AssignManualAsync(
            fixture.OrganizationId, fixture.ActorId, main.GroupId, entry.EntryId, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.AssignManualAsync(
            fixture.OrganizationId, fixture.ActorId, inactive.GroupId, entry.EntryId, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => fixture.Service.AssignManualAsync(
            Guid.NewGuid(), fixture.ActorId, group.GroupId, entry.EntryId, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.AssignManualAsync(
            fixture.OrganizationId, fixture.ActorId, group.GroupId, entry.EntryId, default));
    }

    /// <summary>Berücksichtigt nur als verbandsmeldungsrelevant markierte Gruppen und lehnt deren manuelle Zuordnung ab.</summary>
    [Fact]
    public async Task NonRelevantGroupsAreExcludedAndCannotBeAssignedManually()
    {
        await using var fixture = await Fixture.CreateAsync();
        var ignored = fixture.AddGroup("Fußball", null, relevant: false);
        var relevant = fixture.AddGroup("Turnen", null);
        await fixture.Db.SaveChangesAsync();
        var csv = Encoding.UTF8.GetBytes(
            "Sportart/Disziplin;Fachsportart im Sportverband;SFV-Nummer\n" +
            "Fußball;Fußball;09\n" +
            "Turnen;Turnen;34\n");
        var result = await fixture.Service.ImportAsync(fixture.OrganizationId, fixture.ActorId, "liste.csv", csv, default);
        Assert.DoesNotContain(result.Report, item => item.GroupId == ignored.GroupId);
        Assert.Contains(result.Report, item => item.GroupId == relevant.GroupId);
        Assert.Null(fixture.Db.Groups.Single(item => item.GroupId == ignored.GroupId).SportDivisionCode);
        Assert.Equal("34", fixture.Db.Groups.Single(item => item.GroupId == relevant.GroupId).SportDivisionCode);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.AssignManualAsync(
            fixture.OrganizationId, fixture.ActorId, ignored.GroupId, result.Entries[0].EntryId, default));
    }

    /// <summary>Verlangt für Lesen und Schreiben die zusätzlichen Administrationsrechte.</summary>
    [Fact]
    public async Task ControllerRequiresAdministrationReadAndWrite()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.GrantPermissionsAsync("members.read");
        var controller = fixture.CreateController(fixture.ActorId);
        Assert.IsType<ForbidResult>((await controller.GetAssignment(default)).Result);
        var file = new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "file", "liste.csv");
        Assert.IsType<ForbidResult>((await controller.Import(file, default)).Result);

        await fixture.GrantPermissionsAsync("administration.read");
        Assert.IsType<OkObjectResult>((await controller.GetAssignment(default)).Result);
        Assert.IsType<ForbidResult>((await controller.Import(file, default)).Result);

        await fixture.GrantPermissionsAsync("administration.write");
        var badRequest = await controller.Import(file, default);
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ObjectResult>(badRequest.Result).StatusCode);
    }

    /// <summary>Stellt Organisation, Admin, Gruppen und den Dienst für die BLSV-Zuordnungstests bereit.</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public Guid ActorId { get; } = Guid.NewGuid();
        public WeVereinDbContext Db { get; } = new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public BlsvDivisionAssignmentService Service => new(Db);

        /// <summary>Legt Organisation und Akteur an.</summary>
        public static async Task<Fixture> CreateAsync()
        {
            var fixture = new Fixture();
            fixture.Db.Organizations.Add(new Organization { OrganizationId = fixture.OrganizationId, Name = "Testverein" });
            fixture.Db.Users.Add(new Administrator
            {
                Id = fixture.ActorId, OrganizationId = fixture.OrganizationId, UserName = "admin",
                Email = "admin@example.invalid", Status = "Active"
            });
            await fixture.Db.SaveChangesAsync();
            return fixture;
        }

        /// <summary>Ergänzt eine Gruppe für den Abgleich.</summary>
        public Group AddGroup(string name, string? code, bool isMain = false, bool active = true, bool relevant = true)
        {
            var group = new Group
            {
                GroupId = Guid.NewGuid(), OrganizationId = OrganizationId, Name = name,
                SportDivisionCode = code, IsMainGroup = isMain, IsActive = active, IsClubAssociationRelevant = relevant
            };
            Db.Groups.Add(group);
            return group;
        }

        /// <summary>Erteilt dem Testakteur direkte Berechtigungen.</summary>
        public async Task GrantPermissionsAsync(params string[] permissions)
        {
            foreach (var permission in permissions)
                Db.UserClaims.Add(new IdentityUserClaim<Guid>
                {
                    UserId = ActorId, ClaimType = "permission", ClaimValue = permission
                });
            await Db.SaveChangesAsync();
        }

        /// <summary>Erzeugt einen Controller mit der Sitzung des Testakteurs.</summary>
        public BlsvDivisionController CreateController(Guid actorId)
        {
            var service = new BlsvDivisionAssignmentService(Db);
            return new BlsvDivisionController(service, Db)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(
                        [
                            new Claim("organization_id", OrganizationId.ToString()),
                            new Claim(ClaimTypes.NameIdentifier, actorId.ToString())
                        ], "test"))
                    }
                }
            };
        }

        /// <summary>Gibt den Datenbankkontext frei.</summary>
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }
}
