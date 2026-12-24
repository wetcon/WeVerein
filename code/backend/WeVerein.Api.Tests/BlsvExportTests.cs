using System.IO.Compression;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Inhalt, Sperrregeln und Datenherkunft der BLSV-Bestandserhebung.</summary>
public sealed class BlsvExportTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Meldet jede Sparte einmal je Mitglied, lässt Hauptverein und Gruppen ohne Kennzeichen aus und protokolliert ohne Namen.</summary>
    [Fact]
    public async Task ExportWritesOneRowPerSportDivisionWithoutMainGroup()
    {
        await using var fixture = await Fixture.CreateAsync();
        var mia = fixture.AddMember("Mia", "Beispiel", "w");
        var ben = fixture.AddMember("Ben", "Adler", "m");
        fixture.Assign(mia, fixture.AddGroup("Fußball", "09"));
        fixture.Assign(mia, fixture.AddGroup("Fußball Jugend", "09"));
        fixture.Assign(mia, fixture.AddGroup("Turnen", "34"));
        fixture.Assign(mia, fixture.AddGroup("Förderverein", null));
        fixture.Assign(mia, fixture.AddGroup("Hauptverein", "77", isMain: true));
        fixture.Assign(ben, fixture.AddGroup("Passive", "99"));
        fixture.AddMember(null, null, null).MemberType = "Company";
        await fixture.Db.SaveChangesAsync();

        var preview = Assert.IsType<BlsvExportPreviewResponse>(
            Assert.IsType<OkObjectResult>((await fixture.Controller.Preview(default)).Result).Value);
        Assert.Equal((2, 3, 1), (preview.MemberCount, preview.RowCount, preview.SkippedCompanyCount));
        Assert.Equal(["Förderverein"], preview.GroupsWithoutCode);
        Assert.Empty(preview.Issues);

        var file = Assert.IsType<FileContentResult>(await fixture.Controller.Export(default));
        Assert.StartsWith("blsv-bestandserhebung-", file.FileDownloadName);
        Assert.EndsWith(".xlsx", file.FileDownloadName);
        Assert.Equal(
        [
            "Titel|Name|Vorname|Namenszusatz|Geschlecht|Geburtsdatum|Spartenkennzeichen",
            "|Adler|Ben||m|03.03.1945|99",
            "|Beispiel|Mia||w|03.03.1945|09",
            "|Beispiel|Mia||w|03.03.1945|34"
        ], ReadRows(file.FileContents));

        var audit = await fixture.Db.AuditEntries.SingleAsync(item => item.Action == "MemberBlsvExported");
        Assert.DoesNotContain("Beispiel", audit.ChangeSummary);
    }

    /// <summary>Sperrt den Export, solange ein Mitglied keiner Gruppe mit Spartenkennzeichen angehört.</summary>
    [Fact]
    public async Task ExportIsBlockedUntilEveryMemberHasGroupWithCode()
    {
        await using var fixture = await Fixture.CreateAsync();
        var soccer = fixture.AddGroup("Fußball", "09");
        fixture.Assign(fixture.AddMember("Mia", "Beispiel", "w"), soccer);
        var passive = fixture.AddMember("Ben", "Adler", "m");
        fixture.Assign(passive, fixture.AddGroup("Hauptverein", "77", isMain: true));
        fixture.Assign(passive, fixture.AddGroup("Förderverein", null));
        fixture.Assign(passive, fixture.AddGroup("Tennis", "32"), until: Today.AddDays(-5));
        await fixture.Db.SaveChangesAsync();

        var preview = await fixture.Service.PreviewAsync(fixture.OrganizationId, default);
        var issue = Assert.Single(preview.Issues);
        Assert.Equal(passive.MemberId, issue.MemberId);
        Assert.Equal(["sportDivisionCode"], issue.MissingFields);
        var blocked = Assert.IsType<ObjectResult>(await fixture.Controller.Export(default));
        Assert.Equal(StatusCodes.Status409Conflict, blocked.StatusCode);
        Assert.Empty(await fixture.Db.AuditEntries.ToListAsync());

        fixture.Assign(passive, soccer);
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<FileContentResult>(await fixture.Controller.Export(default));
    }

    /// <summary>Ignoriert nicht als verbandsmeldungsrelevant markierte Gruppen bei Kennzeichen und Warnungen.</summary>
    [Fact]
    public async Task ExportIgnoresNonRelevantGroups()
    {
        await using var fixture = await Fixture.CreateAsync();
        var member = fixture.AddMember("Mia", "Beispiel", "w");
        fixture.Assign(member, fixture.AddGroup("Fußball", "09"));
        var ignored = fixture.AddGroup("Vorstandschaft", null);
        ignored.IsClubAssociationRelevant = false;
        fixture.Assign(member, ignored);
        await fixture.Db.SaveChangesAsync();
        var preview = await fixture.Service.PreviewAsync(fixture.OrganizationId, default);
        Assert.Empty(preview.GroupsWithoutCode);
        Assert.Empty(preview.Issues);
        var file = Assert.IsType<FileContentResult>(await fixture.Controller.Export(default));
        Assert.Equal(["|Beispiel|Mia||w|03.03.1945|09"], ReadRows(file.FileContents).Skip(1).ToArray());
    }

    /// <summary>Benennt fehlende Pflichtangaben und lehnt eine Meldung ohne Mitglieder ab.</summary>
    [Fact]
    public async Task ExportReportsMissingMandatoryFields()
    {
        await using var fixture = await Fixture.CreateAsync();
        Assert.Equal(StatusCodes.Status409Conflict,
            Assert.IsType<ObjectResult>(await fixture.Controller.Export(default)).StatusCode);
        var member = fixture.AddMember("Mia", " ", null);
        member.BirthDate = null;
        fixture.Assign(member, fixture.AddGroup("Fußball", "09"));
        await fixture.Db.SaveChangesAsync();

        var issue = Assert.Single((await fixture.Service.PreviewAsync(fixture.OrganizationId, default)).Issues);
        Assert.Equal(["lastName", "birthDate", "gender"], issue.MissingFields);
    }

    /// <summary>Berücksichtigt nur heutige Mitglieder der eigenen Organisation.</summary>
    [Fact]
    public async Task ExportIncludesOnlyCurrentMembersOfOrganization()
    {
        await using var fixture = await Fixture.CreateAsync();
        var group = fixture.AddGroup("Fußball", "09");
        var leaving = fixture.AddMember("Geht", "Noch", "m");
        leaving.Status = "Former";
        leaving.ExitDate = Today.AddDays(10);
        fixture.Assign(leaving, group);
        var left = fixture.AddMember("Ist", "Ausgetreten", null);
        left.ExitDate = Today.AddDays(-10);
        fixture.AddMember("Ohne", "Austrittsdatum", null).Status = "Former";
        fixture.AddMember("Kommt", "Später", null).EntryDate = Today.AddDays(10);
        fixture.AddMember("Im", "Papierkorb", null).IsDeleted = true;
        fixture.AddMember("Anderer", "Verein", null).OrganizationId = Guid.NewGuid();
        await fixture.Db.SaveChangesAsync();

        var preview = await fixture.Service.PreviewAsync(fixture.OrganizationId, default);
        Assert.Equal((1, 1), (preview.MemberCount, preview.RowCount));
        Assert.Empty(preview.Issues);
    }

    /// <summary>Schlägt Verbandsnummern nur für als eigenes Wort enthaltene Sportarten vor.</summary>
    [Theory]
    [InlineData("Fußball Jugend", "09")]
    [InlineData("Tischtennis", "33")]
    [InlineData("Padel-Tennis", "32")]
    [InlineData("Eltern-Kind-Turnen", "34")]
    [InlineData("Breitensport", null)]
    [InlineData("Förderverein", null)]
    public void SuggestionUsesSportNamedInGroup(string groupName, string? expected) =>
        Assert.Equal(expected, BlsvSportDivisions.Suggest(groupName));

    /// <summary>Speichert, entfernt und prüft das Spartenkennzeichen einer Gruppe und sperrt es für den Hauptverein.</summary>
    [Fact]
    public async Task GroupStoresValidatedSportDivisionCode()
    {
        await using var fixture = await Fixture.CreateAsync();
        var main = fixture.AddGroup("Hauptverein", null, isMain: true);
        await fixture.Db.SaveChangesAsync();
        var administration = fixture.Administration;

        var created = await administration.CreateGroupAsync(fixture.OrganizationId, fixture.ActorId,
            new GroupRequest { Name = "Fußball", SportDivisionCode = " F " }, default);
        Assert.Equal("F", created.SportDivisionCode);
        Assert.Equal("09", created.SuggestedSportDivisionCode);
        await Assert.ThrowsAsync<ArgumentException>(() => administration.UpdateGroupAsync(
            fixture.OrganizationId, fixture.ActorId, created.GroupId, new GroupRequest { SportDivisionCode = "09,34" }, default));
        var unchanged = await administration.UpdateGroupAsync(
            fixture.OrganizationId, fixture.ActorId, created.GroupId, new GroupRequest { Description = "Neu" }, default);
        Assert.Equal("F", unchanged!.SportDivisionCode);
        var cleared = await administration.UpdateGroupAsync(
            fixture.OrganizationId, fixture.ActorId, created.GroupId, new GroupRequest { SportDivisionCode = "" }, default);
        Assert.Null(cleared!.SportDivisionCode);
        await Assert.ThrowsAsync<InvalidOperationException>(() => administration.UpdateGroupAsync(
            fixture.OrganizationId, fixture.ActorId, main.GroupId, new GroupRequest { SportDivisionCode = "09" }, default));
    }

    /// <summary>Übernimmt beim Upgrade das zuletzt importierte Geschlecht und bei neuen Importen die Quellspalte.</summary>
    [Fact]
    public async Task GenderIsTakenFromStoredAndNewDfbNetData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261223104529_Stage16Courses");
        var organizationId = Guid.NewGuid();
        var male = Guid.NewGuid();
        var female = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({organizationId}, {"Verein"}, {0L})");
        foreach (var memberId in new[] { male, female, unknown })
            await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted) VALUES ({memberId}, {organizationId}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false})");
        foreach (var (memberId, gender, importedAt) in new[]
                 {
                     (male, "weiblich", 1L), (male, "männlich", 2L), (male, "", 3L), (female, "Weiblich", 1L), (unknown, "", 1L)
                 })
        {
            var source = JsonSerializer.Serialize(new Dictionary<string, string> { ["Geschlecht"] = gender });
            await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportSources (DfbNetImportSourceId, OrganizationId, MemberId, ExternalNumber, SourceData, ImportedAt) VALUES ({Guid.NewGuid()}, {organizationId}, {memberId}, {"1"}, {source}, {importedAt})");
        }

        await migrator.MigrateAsync();

        var genders = await db.Members.AsNoTracking().ToDictionaryAsync(item => item.MemberId, item => item.Gender);
        Assert.Equal("m", genders[male]);
        Assert.Equal("w", genders[female]);
        Assert.Null(genders[unknown]);

        var actorId = Guid.NewGuid();
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes(
            "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Geschlecht\n42;Mia;Test;01.01.2000;Weg;Ort;12345;weiblich");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        await service.ImportAsync(organizationId, actorId, file, new(preview.Revision!, [new(2, "new", [])]), default);
        db.ChangeTracker.Clear();
        Assert.Equal("w", (await db.Members.SingleAsync(item => item.FirstName == "Mia")).Gender);
    }

    /// <summary>Liest die Zellen des Tabellenblatts als durch senkrechte Striche getrennte Zeilen.</summary>
    private static string[] ReadRows(byte[] content)
    {
        using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
        using var stream = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var sheet = XDocument.Load(stream);
        var ns = sheet.Root!.Name.Namespace;
        return sheet.Descendants(ns + "row").Select(row => string.Join("|", "ABCDEFG".Select(column =>
            row.Elements(ns + "c").SingleOrDefault(cell => cell.Attribute("r")!.Value[0] == column)?.Value ?? ""))).ToArray();
    }

    /// <summary>Stellt eine leere Organisation mit Export-Controller und kurzen Hilfen zum Anlegen von Daten bereit.</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public Guid ActorId { get; } = Guid.NewGuid();
        public WeVereinDbContext Db { get; } = new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public BlsvExportService Service => new(Db);
        public AdministrationService Administration => AdministrationTests.CreateAdministrationService(Db);
        public BlsvExportController Controller => new(Service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim("organization_id", OrganizationId.ToString()),
                        new Claim(ClaimTypes.NameIdentifier, ActorId.ToString())
                    ], "test"))
                }
            }
        };

        /// <summary>Legt die Datenbank mit der Testorganisation an.</summary>
        public static async Task<Fixture> CreateAsync()
        {
            var fixture = new Fixture();
            fixture.Db.Organizations.Add(new Organization { OrganizationId = fixture.OrganizationId, Name = "Testverein" });
            await fixture.Db.SaveChangesAsync();
            return fixture;
        }

        /// <summary>Fügt ein aktives Personenmitglied hinzu.</summary>
        public Member AddMember(string? firstName, string? lastName, string? gender)
        {
            var member = new Member
            {
                MemberId = Guid.NewGuid(), OrganizationId = OrganizationId, MemberType = "Person", Status = "Active",
                FirstName = firstName, LastName = lastName, Gender = gender, BirthDate = new DateOnly(1945, 3, 3)
            };
            Db.Members.Add(member);
            return member;
        }

        /// <summary>Fügt eine aktive Gruppe mit optionalem Spartenkennzeichen hinzu.</summary>
        public Group AddGroup(string name, string? code, bool isMain = false)
        {
            var group = new Group
            {
                GroupId = Guid.NewGuid(), OrganizationId = OrganizationId, Name = name,
                SportDivisionCode = code, IsMainGroup = isMain
            };
            Db.Groups.Add(group);
            return group;
        }

        /// <summary>Ordnet ein Mitglied einer Gruppe zu, optional mit Enddatum.</summary>
        public void Assign(Member member, Group group, DateOnly? until = null) =>
            Db.GroupAssignments.Add(new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = OrganizationId, GroupId = group.GroupId,
                MemberId = member.MemberId, ValidFrom = new DateOnly(2020, 1, 1), ValidUntil = until
            });

        /// <summary>Gibt den Datenbankkontext frei.</summary>
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }
}
