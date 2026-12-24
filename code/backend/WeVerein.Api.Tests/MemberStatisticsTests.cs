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

/// <summary>Prüft Statistikvorlagen, Altersberechnung, historische Gruppenauswertungen, CSV und Löschregeln.</summary>
public sealed class MemberStatisticsTests
{
    /// <summary>Validiert Altersstufen, speichert Vorlagen und protokolliert Änderungen und Löschungen.</summary>
    [Fact]
    public async Task TemplateValidationStoresEditsAndAudits()
    {
        await using var fixture = await Fixture.CreateAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CreateTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, Template("Lücke", [Tier(0, 5), Tier(7, null)]), default));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CreateTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, Template("Offen", [Tier(0, null), Tier(1, null)]), default));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CreateTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, Template("Geschlossen", [Tier(0, 5), Tier(6, 10)]), default));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CreateTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, Template("Start", [Tier(1, null)]), default));

        var created = await fixture.Service.CreateTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, Template("Altersstruktur", [Tier(0, 5), Tier(6, 17), Tier(18, null)]), default);
        Assert.Equal(["0–5 Jahre", "6–17 Jahre", "18 Jahre und älter"], created.AgeTiers.Select(item => item.Label));
        var updated = await fixture.Service.UpdateTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, created.TemplateId,
            Template("Neu", [Tier(0, 17), Tier(18, null)], gender: true), default);
        Assert.True(updated!.IncludeGenderBreakdown);
        Assert.Equal(2, (await fixture.Service.ListTemplatesAsync(fixture.OrganizationId, default)).Single().AgeTiers.Count);
        Assert.True(await fixture.Service.DeleteTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, created.TemplateId, default));
        Assert.Empty(await fixture.Service.ListTemplatesAsync(fixture.OrganizationId, default));
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "MemberStatisticTemplateCreated");
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "MemberStatisticTemplateUpdated");
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "MemberStatisticTemplateDeleted");
    }

    /// <summary>Berechnet vollendetes Alter mit Schalttagsregel und Jahrdifferenz zum Stichtag.</summary>
    [Fact]
    public void AgeCalculationHandlesLeapDayAndYearDifference()
    {
        var birth = new DateOnly(2000, 2, 29);
        Assert.Equal(22, MemberStatisticService.ComputeAge(birth, new DateOnly(2023, 2, 28), MemberStatisticService.CompletedAgeMethod));
        Assert.Equal(23, MemberStatisticService.ComputeAge(birth, new DateOnly(2023, 3, 1), MemberStatisticService.CompletedAgeMethod));
        Assert.Equal(23, MemberStatisticService.ComputeAge(birth, new DateOnly(2023, 1, 1), MemberStatisticService.YearDifferenceMethod));
        Assert.Null(MemberStatisticService.ComputeAge(new DateOnly(2030, 1, 1), new DateOnly(2023, 1, 1), MemberStatisticService.CompletedAgeMethod));
        Assert.Null(MemberStatisticService.ComputeAge(null, new DateOnly(2023, 1, 1), MemberStatisticService.CompletedAgeMethod));
    }

    /// <summary>Zählt Mitgliedschaften am Stichtag inklusive Randtagen, Papierkorb, Firmen, unbekanntem Alter und Geschlecht.</summary>
    [Fact]
    public async Task ClubEvaluationCountsHistoricalMembershipsCompaniesAndUnknownAge()
    {
        await using var fixture = await Fixture.CreateAsync();
        var template = await fixture.CreateTemplateAsync(gender: true);
        var current = fixture.AddMember("Ada", "Lovelace", "w", new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 10), null);
        var includedOnExit = fixture.AddMember("Ben", "Adler", "m", new DateOnly(1990, 5, 5), new DateOnly(1990, 5, 5), new DateOnly(2020, 12, 31));
        var excludedAfterExit = fixture.AddMember("Cara", "Alt", "w", new DateOnly(1980, 1, 1), new DateOnly(1980, 1, 1), new DateOnly(2019, 12, 31));
        var unknown = fixture.AddMember("Dora", "Unbekannt", null, null, new DateOnly(2020, 1, 1), null);
        unknown.IsDeleted = true;
        var company = fixture.AddMember(null, null, null, null, new DateOnly(2000, 1, 1), null, type: "Company");
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Service.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest { CutoffDate = new DateOnly(2020, 12, 31), Scope = "Club" }, default);
        var overall = result.Result.Overall;
        Assert.Equal("Club", result.Result.Scope);
        Assert.Equal(0, overall.AgeTiers[0].Total);
        Assert.Equal(2, overall.AgeTiers[1].Total);
        Assert.Equal(1, overall.UnknownAge.Total);
        Assert.Equal(3, overall.PersonTotal);
        Assert.Equal(1, overall.CompanyCount);
        Assert.Equal(1, overall.AgeTiers[1].Female);
        Assert.Equal(1, overall.AgeTiers[1].Male);
        Assert.Equal(2, result.DataNotes.Count);
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "MemberStatisticEvaluationCreated");

        var future = await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.ExecuteAsync(
            fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest { CutoffDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), Scope = "Club" }, default));
        Assert.Contains("Zukunft", future.Message);
    }

    /// <summary>Erzeugt getrennte Gruppenergebnisse und eine bereinigte Gesamtzahl ohne automatische Untergruppen.</summary>
    [Fact]
    public async Task GroupEvaluationSeparatesGroupsAndDeduplicatesOverall()
    {
        await using var fixture = await Fixture.CreateAsync();
        var template = await fixture.CreateTemplateAsync(gender: false);
        var youth = fixture.AddGroup("Jugend", active: true);
        var child = fixture.AddGroup("Bambini", active: true, parent: youth.GroupId);
        var inactive = fixture.AddGroup("Ehemalige", active: false);
        var member = fixture.AddMember("Ada", "Lovelace", "w", new DateOnly(2010, 1, 1), new DateOnly(2010, 1, 1), null);
        var other = fixture.AddMember("Ben", "Adler", "m", new DateOnly(2011, 1, 1), new DateOnly(2011, 1, 1), null);
        await fixture.Db.SaveChangesAsync();
        fixture.Assign(member, youth, new DateOnly(2020, 1, 1), new DateOnly(2025, 12, 31));
        fixture.Assign(member, child, new DateOnly(2020, 1, 1), new DateOnly(2025, 12, 31));
        fixture.Assign(other, youth, new DateOnly(2020, 1, 1), null);
        fixture.Assign(other, inactive, new DateOnly(2020, 1, 1), null);
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Service.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest
            {
                CutoffDate = new DateOnly(2025, 12, 31), Scope = "Groups",
                GroupIds = [youth.GroupId, inactive.GroupId]
            }, default);
        Assert.Equal(2, result.Result.GroupResults.Count);
        Assert.Equal(2, result.Result.GroupResults.Single(item => item.GroupId == youth.GroupId).PersonTotal);
        Assert.Equal(2, result.Result.GroupResults.Single(item => item.GroupId == youth.GroupId).AgeTiers[0].Total);
        Assert.Equal(2, result.Result.Overall.PersonTotal);
        Assert.DoesNotContain(result.Result.GroupResults, item => item.GroupId == child.GroupId);
        var groupResult = result.Result.GroupResults.Single(item => item.GroupId == youth.GroupId);
        Assert.Equal(0, groupResult.AgeTiers[0].Male);
        Assert.Equal(0, groupResult.AgeTiers[0].Female);

        var inactiveResult = await fixture.Service.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest
            {
                CutoffDate = new DateOnly(2025, 12, 31), Scope = "Groups", GroupIds = [inactive.GroupId]
            }, default);
        Assert.Equal(1, inactiveResult.Result.GroupResults.Single().PersonTotal);
    }

    /// <summary>Berücksichtigt im Papierkorb vorhandene Gruppen samt gespeicherter Zuordnungen und weist Lücken aus.</summary>
    [Fact]
    public async Task DeletedGroupAndLegacyGroupIdsAreHandledWithDataNotes()
    {
        await using var fixture = await Fixture.CreateAsync();
        var template = await fixture.CreateTemplateAsync(gender: false);
        var group = fixture.AddGroup("Turnen", active: true);
        var legacyGroup = fixture.AddGroup("Alt", active: true);
        var member = fixture.AddMember("Ada", "Lovelace", "w", new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 1), null);
        member.GroupIds = System.Text.Json.JsonSerializer.Serialize(new[] { legacyGroup.GroupId });
        await fixture.Db.SaveChangesAsync();
        fixture.Assign(member, group, new DateOnly(2020, 1, 1), new DateOnly(2025, 12, 31));
        fixture.Assign(member, legacyGroup, new DateOnly(2020, 1, 1), new DateOnly(2020, 2, 1));
        await fixture.Db.SaveChangesAsync();
        group.IsDeleted = true;
        var snapshot = new
        {
            Group = group,
            Assignments = fixture.Db.GroupAssignments.Where(item => item.GroupId == group.GroupId).ToArray()
        };
        fixture.Db.GroupAssignments.RemoveRange(fixture.Db.GroupAssignments.Where(item => item.GroupId == group.GroupId));
        fixture.Db.RecycleBinEntries.Add(new RecycleBinEntry
        {
            RecycleBinEntryId = Guid.NewGuid(), OrganizationId = fixture.OrganizationId, EntityType = "Group",
            EntityId = group.GroupId, EntityData = System.Text.Json.JsonSerializer.Serialize(snapshot),
            DeletedBy = fixture.ActorId, DeletedAt = DateTimeOffset.UtcNow
        });
        fixture.Db.GroupAssignments.RemoveRange(fixture.Db.GroupAssignments.Where(item => item.GroupId == legacyGroup.GroupId));
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Service.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest
            {
                CutoffDate = new DateOnly(2024, 6, 1), Scope = "Groups",
                GroupIds = [group.GroupId, legacyGroup.GroupId]
            }, default);
        Assert.Equal(1, result.Result.GroupResults.Single(item => item.GroupId == group.GroupId).PersonTotal);
        Assert.Equal(0, result.Result.GroupResults.Single(item => item.GroupId == legacyGroup.GroupId).PersonTotal);
        Assert.Contains(result.DataNotes, note => note.Contains("Stammdaten"));
        Assert.Contains(result.DataNotes, note => note.Contains("Papierkorb"));
    }

    /// <summary>Erhält gespeicherte Auswertungen bei Daten- und Vorlagenänderungen und lässt Löschungen unabhängig zu.</summary>
    [Fact]
    public async Task SavedEvaluationRemainsUnchangedAndIndependentOfTemplate()
    {
        await using var fixture = await Fixture.CreateAsync();
        var template = await fixture.CreateTemplateAsync(gender: false);
        var member = fixture.AddMember("Ada", "Lovelace", "w", new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 1), null);
        await fixture.Db.SaveChangesAsync();
        var first = await fixture.Service.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest { CutoffDate = new DateOnly(2025, 1, 1), Scope = "Club" }, default);
        Assert.Equal(0, first.Result.Overall.AgeTiers[0].Total);
        Assert.Equal(1, first.Result.Overall.AgeTiers[1].Total);

        member.BirthDate = new DateOnly(2015, 1, 1);
        await fixture.Db.SaveChangesAsync();
        var second = await fixture.Service.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest { CutoffDate = new DateOnly(2025, 1, 1), Scope = "Club" }, default);
        Assert.Equal(1, second.Result.Overall.AgeTiers[0].Total);
        await fixture.Service.UpdateTemplateAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            Template("Geändert", [Tier(0, 99), Tier(100, null)]), default);
        var stored = await fixture.Service.GetEvaluationAsync(fixture.OrganizationId, first.EvaluationId, default);
        Assert.Equal("Altersstruktur", stored!.TemplateDefinition.Name);
        Assert.Equal(2, stored.TemplateDefinition.AgeTiers.Count);
        Assert.Equal(1, stored.Result.Overall.AgeTiers[1].Total);
        Assert.Equal(0, second.Result.Overall.AgeTiers[1].Total);

        Assert.True(await fixture.Service.DeleteTemplateAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId, default));
        var afterTemplateDelete = await fixture.Service.GetEvaluationAsync(fixture.OrganizationId, first.EvaluationId, default);
        Assert.NotNull(afterTemplateDelete);
        Assert.Null(afterTemplateDelete!.TemplateId);
        Assert.Equal("Altersstruktur", afterTemplateDelete.TemplateDefinition.Name);
        Assert.True(await fixture.Service.DeleteEvaluationAsync(fixture.OrganizationId, fixture.ActorId, first.EvaluationId, default));
        Assert.Null(await fixture.Service.GetEvaluationAsync(fixture.OrganizationId, first.EvaluationId, default));
        Assert.Single(await fixture.Service.ListEvaluationsAsync(fixture.OrganizationId, default));
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "MemberStatisticEvaluationDeleted");
    }

    /// <summary>Exportiert dieselben Ergebniszahlen als UTF-8-CSV mit Stichtag, Definition und Gruppenumfang.</summary>
    [Fact]
    public async Task CsvExportContainsMetadataAndSameNumbers()
    {
        await using var fixture = await Fixture.CreateAsync();
        var template = await fixture.CreateTemplateAsync(gender: true);
        fixture.AddMember("Ada", "Lovelace", "w", new DateOnly(2010, 1, 1), new DateOnly(2010, 1, 1), null);
        await fixture.Db.SaveChangesAsync();
        var evaluation = await fixture.Service.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest { CutoffDate = new DateOnly(2025, 1, 1), Scope = "Club" }, default);
        var file = await fixture.Service.ExportCsvAsync(fixture.OrganizationId, evaluation.EvaluationId, default);
        Assert.StartsWith("mitgliederstatistik-2025-01-01", file!.FileName);
        Assert.Equal([0xEF, 0xBB, 0xBF], file.Content.Take(3).ToArray());
        var text = Encoding.UTF8.GetString(file.Content);
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("Vorlage", lines[0]);
        Assert.Contains("Altersstufen", lines[0]);
        Assert.Contains("Geschlechteraufschlüsselung", lines[0]);
        Assert.Contains("2025-01-01", lines[1]);
        Assert.Contains("Altersstruktur", lines[1]);
        Assert.Contains("0–17 Jahre", lines[1]);
        Assert.Contains("Personen gesamt", text);
        Assert.Contains("Firmen", text);
        Assert.Contains("Alter unbekannt", text);
    }

    /// <summary>Ersetzt eine Gruppenzuordnung beim regulären Beenden durch einen Zeitraum und lässt die Korrektur-Löschung zu.</summary>
    [Fact]
    public async Task RegularEndingPreservesAssignmentForHistoryWhileRemovalDeletesIt()
    {
        await using var fixture = await Fixture.CreateAsync();
        var member = fixture.AddMember("Ada", "Lovelace", "w", new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 1), null);
        var group = fixture.AddGroup("Turnen", active: true);
        var main = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = fixture.OrganizationId, Name = "Hauptverein", IsMainGroup = true
        };
        fixture.Db.Groups.Add(main);
        await fixture.Db.SaveChangesAsync();
        await fixture.Db.GroupAssignments.AddAsync(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = fixture.OrganizationId, GroupId = main.GroupId,
            MemberId = member.MemberId, ValidFrom = new DateOnly(2000, 1, 1)
        });
        await fixture.Db.GroupAssignments.AddAsync(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = fixture.OrganizationId, GroupId = group.GroupId,
            MemberId = member.MemberId, ValidFrom = new DateOnly(2020, 1, 1)
        });
        await fixture.Db.SaveChangesAsync();
        var assignment = fixture.Db.GroupAssignments.Single(item => item.GroupId == group.GroupId);
        var administration = fixture.CreateAdministrationService();
        await administration.EndGroupAssignmentAsync(
            fixture.OrganizationId, fixture.ActorId, group.GroupId, assignment.GroupAssignmentId,
            new DateOnly(2024, 6, 30), default);
        var ended = fixture.Db.GroupAssignments.Single(item => item.GroupId == group.GroupId);
        Assert.Equal(new DateOnly(2024, 6, 30), ended.ValidUntil);
        Assert.Contains(fixture.Db.AuditEntries, item => item.Action == "GroupAssignmentEnded");
        await Assert.ThrowsAsync<ArgumentException>(() => administration.EndGroupAssignmentAsync(
            fixture.OrganizationId, fixture.ActorId, group.GroupId, assignment.GroupAssignmentId,
            new DateOnly(2019, 12, 31), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => administration.EndGroupAssignmentAsync(
            fixture.OrganizationId, fixture.ActorId, group.GroupId, assignment.GroupAssignmentId,
            new DateOnly(2024, 6, 30), default));
        var mainAssignment = fixture.Db.GroupAssignments.Single(item => item.GroupId == main.GroupId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => administration.EndGroupAssignmentAsync(
            fixture.OrganizationId, fixture.ActorId, main.GroupId, mainAssignment.GroupAssignmentId,
            new DateOnly(2024, 6, 30), default));

        var statistics = new MemberStatisticService(fixture.Db);
        var template = await statistics.CreateTemplateAsync(fixture.OrganizationId, fixture.ActorId,
            Template("Gruppenhistorie", [Tier(0, null)]), default);
        var inside = await statistics.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest
            {
                CutoffDate = new DateOnly(2024, 6, 30), Scope = "Groups", GroupIds = [group.GroupId]
            }, default);
        Assert.Equal(1, inside.Result.Overall.PersonTotal);
        var after = await statistics.ExecuteAsync(fixture.OrganizationId, fixture.ActorId, template.TemplateId,
            new MemberStatisticEvaluationRequest
            {
                CutoffDate = new DateOnly(2024, 7, 1), Scope = "Groups", GroupIds = [group.GroupId]
            }, default);
        Assert.Equal(0, after.Result.Overall.PersonTotal);

        var second = fixture.AddGroup("Handball", active: true);
        await fixture.Db.SaveChangesAsync();
        var created = await administration.AssignGroupAsync(
            fixture.OrganizationId, fixture.ActorId, second.GroupId,
            new GroupAssignmentRequest("Member", member.MemberId, new DateOnly(2020, 1, 1)), default);
        Assert.True(await administration.RemoveGroupAssignmentAsync(
            fixture.OrganizationId, fixture.ActorId, second.GroupId, created.GroupAssignmentId, default));
        Assert.DoesNotContain(fixture.Db.GroupAssignments, item => item.GroupId == second.GroupId);
    }

    /// <summary>Verlangt Mitgliederschreibrecht für Änderungen und bestätigte Löschungen.</summary>
    [Fact]
    public async Task ControllerRequiresMemberWriteAndConfirmationForDeletion()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.GrantPermissionsAsync("members.read");
        var controller = fixture.CreateController();
        Assert.IsType<ForbidResult>((await controller.CreateTemplate(
            Template("Test", [Tier(0, null)]), default)).Result);
        var created = await fixture.Service.CreateTemplateAsync(
            fixture.OrganizationId, fixture.ActorId, Template("Test", [Tier(0, null)]), default);
        Assert.IsType<ForbidResult>(await controller.DeleteTemplate(
            created.TemplateId, new MemberStatisticDeleteRequest(false), default));
        await fixture.GrantPermissionsAsync("members.write");
        var unconfirmed = await controller.DeleteTemplate(
            created.TemplateId, new MemberStatisticDeleteRequest(false), default);
        Assert.IsNotType<NoContentResult>(unconfirmed);
        Assert.Single(await fixture.Service.ListTemplatesAsync(fixture.OrganizationId, default));
        Assert.IsType<NoContentResult>(await controller.DeleteTemplate(
            created.TemplateId, new MemberStatisticDeleteRequest(true), default));
    }

    /// <summary>Erzeugt einen Vorlagenauftrag mit den übergebenen Stufen.</summary>
    private static MemberStatisticTemplateRequest Template(
        string name, IReadOnlyList<MemberStatisticAgeTierRequest> tiers, bool gender = false) =>
        new()
        {
            Name = name, CalculationMethod = MemberStatisticService.CompletedAgeMethod,
            IncludeGenderBreakdown = gender, AgeTiers = tiers
        };

    /// <summary>Erzeugt eine Altersstufeneingabe.</summary>
    private static MemberStatisticAgeTierRequest Tier(int from, int? to) => new() { AgeFrom = from, AgeTo = to };

    /// <summary>Stellt Datenbank, Organisation, Akteur und Testdatenhilfen bereit.</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public Guid ActorId { get; } = Guid.NewGuid();
        public WeVereinDbContext Db { get; } = new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public MemberStatisticService Service => new(Db);

        /// <summary>Legt Organisation und Admin an.</summary>
        public static async Task<Fixture> CreateAsync()
        {
            var fixture = new Fixture();
            fixture.Db.Organizations.Add(new Organization { OrganizationId = fixture.OrganizationId, Name = "Testverein", TimeZone = "UTC" });
            fixture.Db.Users.Add(new Administrator
            {
                Id = fixture.ActorId, OrganizationId = fixture.OrganizationId, UserName = "admin",
                Email = "admin@example.invalid", Status = "Active"
            });
            await fixture.Db.SaveChangesAsync();
            return fixture;
        }

        /// <summary>Legt eine Vorlage mit zwei Stufen 0–17 und 18+ an.</summary>
        public async Task<MemberStatisticTemplateResponse> CreateTemplateAsync(bool gender) =>
            await Service.CreateTemplateAsync(OrganizationId, ActorId,
                Template("Altersstruktur", [Tier(0, 17), Tier(18, null)], gender), default);

        /// <summary>Legt eine Gruppe an.</summary>
        public Group AddGroup(string name, bool active, Guid? parent = null)
        {
            var group = new Group
            {
                GroupId = Guid.NewGuid(), OrganizationId = OrganizationId, Name = name,
                IsActive = active, ParentGroupId = parent
            };
            Db.Groups.Add(group);
            return group;
        }

        /// <summary>Legt ein Mitglied mit Mitgliedschaftszeitraum an.</summary>
        public Member AddMember(
            string? firstName, string? lastName, string? gender, DateOnly? birthDate,
            DateOnly membershipStart, DateOnly? membershipEnd, string type = "Person")
        {
            var member = new Member
            {
                MemberId = Guid.NewGuid(), OrganizationId = OrganizationId, MemberType = type,
                FirstName = firstName, LastName = lastName, CompanyName = type == "Company" ? "Firma GmbH" : null,
                Gender = gender, BirthDate = birthDate, EntryDate = membershipStart, ExitDate = membershipEnd,
                Status = membershipEnd is null ? "Active" : "Former"
            };
            Db.Members.Add(member);
            Db.Memberships.Add(new Membership
            {
                MembershipId = Guid.NewGuid(), OrganizationId = OrganizationId, MemberId = member.MemberId,
                StartDate = membershipStart, EndDate = membershipEnd,
                Status = membershipEnd is null ? "Active" : "Ended", GroupIds = "[]"
            });
            return member;
        }

        /// <summary>Ordnet ein Mitglied einer Gruppe mit Gültigkeitszeitraum zu.</summary>
        public void Assign(Member member, Group group, DateOnly from, DateOnly? until) =>
            Db.GroupAssignments.Add(new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = OrganizationId, GroupId = group.GroupId,
                MemberId = member.MemberId, ValidFrom = from, ValidUntil = until
            });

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

        /// <summary>Erzeugt den Statistikcontroller mit der Sitzung des Testakteurs.</summary>
        public MemberStatisticsController CreateController() =>
            new(new MemberStatisticService(Db), Db)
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

        /// <summary>Erzeugt die Administrationsservice-Instanz für den Gruppenzuordnungstest.</summary>
        public AdministrationService CreateAdministrationService() => AdministrationTests.CreateAdministrationService(Db);

        /// <summary>Gibt den Datenbankkontext frei.</summary>
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }
}
