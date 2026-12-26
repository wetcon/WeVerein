using System.Security.Claims;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Katalogverwaltung, Mitgliedszuordnung, Löschschutz und Migration der Ehrungen.</summary>
public sealed class HonorsTests
{
    /// <summary>Validiert Pflichtname, Länge, Eindeutigkeit und Geltungsbereich im Katalog und protokolliert Änderungen.</summary>
    [Fact]
    public async Task CatalogValidatesCreatesUpdatesAndAuditsHonors()
    {
        var (controller, _, db, organizationId, _, _) = CreateController();
        await using var disposableDb = db;

        var invalid = await controller.Create(new HonorRequest { Name = " ", FeeExemptionScope = "Bad" }, default);
        var errors = ReadValidationErrors(invalid.Result);
        Assert.Contains(nameof(Honor.Name), errors.Keys);
        Assert.Contains(nameof(HonorRequest.FeeExemptionScope), errors.Keys);

        controller.ModelState.Clear();
        var tooLong = await controller.Create(new HonorRequest { Name = new string('x', 201) }, default);
        Assert.Contains(nameof(Honor.Name), ReadValidationErrors(tooLong.Result).Keys);

        controller.ModelState.Clear();
        var createdResult = await controller.Create(new HonorRequest
        {
            Name = " Ehrenmitglied ", Description = " Besondere Verdienste ", FeeExemptionScope = "Main"
        }, default);
        var created = Assert.IsType<HonorResponse>(Assert.IsType<CreatedAtActionResult>(createdResult.Result).Value);
        Assert.Equal("Ehrenmitglied", created.Name);
        Assert.Equal("Besondere Verdienste", created.Description);
        Assert.Equal("Main", created.FeeExemptionScope);
        Assert.True(created.IsActive);

        controller.ModelState.Clear();
        var duplicate = await controller.Create(new HonorRequest { Name = "ehrenmitglied" }, default);
        Assert.Contains(nameof(Honor.Name), ReadValidationErrors(duplicate.Result).Keys);

        controller.ModelState.Clear();
        var update = await controller.Update(created.HonorId,
            JsonDocument.Parse("""{"name":"Ehrenmitglied","isActive":false,"feeExemptionScope":"All","description":null}""").RootElement, default);
        var updated = Assert.IsType<HonorResponse>(Assert.IsType<OkObjectResult>(update.Result).Value);
        Assert.False(updated.IsActive);
        Assert.Equal("All", updated.FeeExemptionScope);
        Assert.Null(updated.Description);
        Assert.Equal("Ehrenmitglied", updated.Name);

        var auditEntries = await db.AuditEntries.Where(item => item.OrganizationId == organizationId).ToListAsync();
        Assert.Contains(auditEntries, item => item.Action == "HonorCreated" && item.EntityId == created.HonorId);
        Assert.Contains(auditEntries, item => item.Action == "HonorUpdated" && item.EntityId == created.HonorId &&
            item.ChangeSummary.Contains("active False"));
        Assert.All(auditEntries, item => Assert.Equal("Honor", item.EntityType));
    }

    /// <summary>Setzt Zuordnungen mit Verleihdatum, verweigert Duplikate, inaktive und fremde Ehrungen und schützt bestehende Zuordnungen.</summary>
    [Fact]
    public async Task MemberHonorsValidateAssignmentsKeepInactiveAndAuditChanges()
    {
        var (honorsController, memberHonorsController, db, organizationId, actorId, memberId) = CreateController();
        await using var disposableDb = db;
        var active = AddHonor(db, organizationId, "Ehrung Aktiv");
        var inactive = AddHonor(db, organizationId, "Ehrung Inaktiv", isActive: false);
        var foreignOrg = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = foreignOrg, Name = "Fremd" });
        var foreign = AddHonor(db, foreignOrg, "Fremd-Ehrung");
        var foreignMember = Guid.NewGuid();
        db.Members.Add(new Member
        {
            MemberId = foreignMember, OrganizationId = foreignOrg, MemberType = "Person", Status = "Active"
        });
        await db.SaveChangesAsync();

        var assignResult = await memberHonorsController.Replace(memberId,
            JsonDocument.Parse($$"""{"honors":[{"honorId":"{{active.HonorId}}","awardedAt":"2024-05-01"}]}""").RootElement, default);
        var assigned = Assert.IsAssignableFrom<IReadOnlyList<MemberHonorResponse>>(Assert.IsType<OkObjectResult>(assignResult).Value);
        var first = Assert.Single(assigned);
        Assert.Equal(active.HonorId, first.HonorId);
        Assert.Equal(new DateOnly(2024, 5, 1), first.AwardedAt);
        Assert.Contains(await db.AuditEntries.Where(item => item.OrganizationId == organizationId).ToListAsync(),
            item => item.Action == "MemberHonorsChanged" && item.EntityId == memberId && item.AdministratorId == actorId);

        memberHonorsController.ModelState.Clear();
        var duplicate = await memberHonorsController.Replace(memberId,
            JsonDocument.Parse($$"""{"honors":[{"honorId":"{{active.HonorId}}"},{"honorId":"{{active.HonorId}}"}]}""").RootElement, default);
        Assert.Contains("honors", ReadValidationErrors(duplicate).Keys);

        memberHonorsController.ModelState.Clear();
        var inactiveResult = await memberHonorsController.Replace(memberId,
            JsonDocument.Parse($$"""[{"honorId":"{{inactive.HonorId}}"}]""").RootElement, default);
        Assert.Contains("honors", ReadValidationErrors(inactiveResult).Keys);

        memberHonorsController.ModelState.Clear();
        var foreignResult = await memberHonorsController.Replace(memberId,
            JsonDocument.Parse($$"""[{"honorId":"{{foreign.HonorId}}"}]""").RootElement, default);
        Assert.Contains("honors", ReadValidationErrors(foreignResult).Keys);

        memberHonorsController.ModelState.Clear();
        var foreignMemberResult = await memberHonorsController.Replace(foreignMember,
            JsonDocument.Parse("[]").RootElement, default);
        Assert.IsType<NotFoundResult>(foreignMemberResult);

        honorsController.ModelState.Clear();
        await honorsController.Update(active.HonorId, JsonDocument.Parse("""{"isActive":false}""").RootElement, default);
        var listResult = await memberHonorsController.List(memberId, default);
        var listed = Assert.IsAssignableFrom<IReadOnlyList<MemberHonorResponse>>(Assert.IsType<OkObjectResult>(listResult).Value);
        Assert.Single(listed);
        Assert.False(listed[0].IsActive);

        memberHonorsController.ModelState.Clear();
        var retainResult = await memberHonorsController.Replace(memberId,
            JsonDocument.Parse($$"""[{"honorId":"{{active.HonorId}}","awardedAt":"2025-01-02"}]""").RootElement, default);
        var retained = Assert.IsAssignableFrom<IReadOnlyList<MemberHonorResponse>>(Assert.IsType<OkObjectResult>(retainResult).Value);
        Assert.Equal(new DateOnly(2025, 1, 2), Assert.Single(retained).AwardedAt);

        memberHonorsController.ModelState.Clear();
        var removeInactive = await memberHonorsController.Replace(memberId,
            JsonDocument.Parse("[]").RootElement, default);
        Assert.IsType<OkObjectResult>(removeInactive);
        Assert.Empty(await db.MemberHonors.Where(item => item.MemberId == memberId).ToListAsync());
    }

    /// <summary>Verweigert das Löschen zugeordneter oder in Forderungen verwendeter Ehrungen und erlaubt es sonst bestätigt.</summary>
    [Fact]
    public async Task DeletingHonorIsBlockedWhileAssignedOrReferencedByClaim()
    {
        var (controller, _, db, organizationId, _, memberId) = CreateController();
        await using var disposableDb = db;
        var assignedHonor = AddHonor(db, organizationId, "Zugeordnet");
        var claimHonor = AddHonor(db, organizationId, "Forderungsbezug");
        var freeHonor = AddHonor(db, organizationId, "Frei");
        db.MemberHonors.Add(new MemberHonor
        {
            MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId, HonorId = assignedHonor.HonorId
        });
        db.ContributionClaims.Add(new ContributionClaim
        {
            ContributionClaimId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId,
            ContributionGroupId = Guid.NewGuid(), ContributionYear = 2026, Amount = 0m, Currency = "EUR",
            Status = "Open", FeeExemptionHonorId = claimHonor.HonorId
        });
        await db.SaveChangesAsync();

        var blockedAssigned = await controller.Delete(assignedHonor.HonorId, default);
        Assert.IsType<ConflictObjectResult>(blockedAssigned);
        var blockedClaim = await controller.Delete(claimHonor.HonorId, default);
        Assert.IsType<ConflictObjectResult>(blockedClaim);
        var deleted = await controller.Delete(freeHonor.HonorId, default);
        Assert.IsType<NoContentResult>(deleted);
        Assert.DoesNotContain(await db.Honors.ToListAsync(), item => item.HonorId == freeHonor.HonorId);
        Assert.Contains(await db.AuditEntries.ToListAsync(), item =>
            item.Action == "HonorDeleted" && item.EntityId == freeHonor.HonorId);
    }

    /// <summary>Überführt bestehende Freitexte einmalig je Organisation ohne Beachtung der Großschreibung und entfernt die alte Spalte.</summary>
    [Fact]
    public async Task MigrationBackfillsLegacyHonorsCaseInsensitively()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261225221946_Stage20MemberInvitationBatches");
        var org1 = Guid.NewGuid(); var org2 = Guid.NewGuid();
        var member1 = Guid.NewGuid(); var member2 = Guid.NewGuid(); var member3 = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({org1}, {"Verein A"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({org2}, {"Verein B"}, {0L})");
        var honors1 = JsonSerializer.Serialize(new[] { "Ehrenmitglied", "ehrenmitglied", " Silber ", "" });
        var honors2 = JsonSerializer.Serialize(new[] { "Gold" });
        await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted, Honors) VALUES ({member1}, {org1}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false}, {honors1})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted, Honors) VALUES ({member2}, {org1}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false}, {honors2})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted, Honors) VALUES ({member3}, {org2}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false}, {honors1})");

        await migrator.MigrateAsync();
        var honors = await db.Honors.AsNoTracking().OrderBy(item => item.OrganizationId).ThenBy(item => item.Name).ToListAsync();
        Assert.Equal(5, honors.Count);
        Assert.Equal(3, honors.Count(item => item.OrganizationId == org1));
        Assert.Equal(2, honors.Count(item => item.OrganizationId == org2));
        Assert.All(honors, item =>
        {
            Assert.Equal("None", item.FeeExemptionScope);
            Assert.True(item.IsActive);
            Assert.Null(item.Description);
        });
        Assert.Equal(1, honors.Count(item => item.OrganizationId == org1 && item.Name.Equals("Ehrenmitglied", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(2, honors.Count(item => item.Name == "Silber"));
        var assignments = await db.MemberHonors.AsNoTracking().ToListAsync();
        Assert.Equal(2, assignments.Count(item => item.MemberId == member1));
        Assert.Single(assignments, item => item.MemberId == member2);
        Assert.Equal(2, assignments.Count(item => item.MemberId == member3));
        Assert.All(assignments, item => Assert.Null(item.AwardedAt));
        foreach (var honor in honors)
        {
            Assert.NotNull(await db.Honors.SingleOrDefaultAsync(item =>
                item.OrganizationId == honor.OrganizationId && item.HonorId == honor.HonorId));
            Assert.All(await db.MemberHonors.Where(item => item.HonorId == honor.HonorId && item.OrganizationId == honor.OrganizationId).ToListAsync(),
                assignment => Assert.Equal(honor.HonorId, assignment.HonorId));
        }
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info('Members')";
        await using var reader = await command.ExecuteReaderAsync();
        var columns = new List<string>();
        while (await reader.ReadAsync()) columns.Add(reader.GetString(1));
        Assert.DoesNotContain("Honors", columns);
    }

    /// <summary>Repariert bereits migrierte kleingeschriebene Kennungen, sodass EF-Core-Abfragen die Ehrungen wieder finden.</summary>
    [Fact]
    public async Task NormalizeHonorIdsMigrationRepairsLowercaseLegacyIds()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261225221946_Stage20MemberInvitationBatches");
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({organizationId}, {"Verein"}, {0L})");
        var honorsJson = JsonSerializer.Serialize(new[] { "Gründungsmitglied" });
        await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted, Honors) VALUES ({memberId}, {organizationId}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false}, {honorsJson})");
        await migrator.MigrateAsync("20261226091554_AddHonors");
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA defer_foreign_keys = ON;");
            await db.Database.ExecuteSqlRawAsync("UPDATE \"Honors\" SET \"HonorId\" = lower(\"HonorId\");");
            await db.Database.ExecuteSqlRawAsync("UPDATE \"MemberHonors\" SET \"MemberHonorId\" = lower(\"MemberHonorId\"), \"HonorId\" = lower(\"HonorId\");");
            await transaction.CommitAsync();
        }

        await migrator.MigrateAsync();
        var honor = await db.Honors.AsNoTracking().SingleAsync(item => item.OrganizationId == organizationId);
        Assert.NotNull(await db.Honors.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.HonorId == honor.HonorId));
        var assignment = await db.MemberHonors.AsNoTracking().SingleAsync(item => item.MemberId == memberId);
        Assert.Equal(honor.HonorId, assignment.HonorId);
    }

    /// <summary>Legt eine Ehrung für Tests direkt in der Datenbank an.</summary>
    private static Honor AddHonor(WeVereinDbContext db, Guid organizationId, string name,
        string scope = "None", bool isActive = true)
    {
        var honor = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = name,
            FeeExemptionScope = scope, IsActive = isActive
        };
        db.Honors.Add(honor);
        return honor;
    }

    /// <summary>Erstellt Controller für eine isolierte In-Memory-Datenbank mit Mitglied und Berechtigungen.</summary>
    private static (HonorsController Honors, MemberHonorsController MemberHonors, WeVereinDbContext Db,
        Guid OrganizationId, Guid AdministratorId, Guid MemberId) CreateController()
    {
        var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active"
        });
        db.SaveChanges();
        var identity = new ClaimsIdentity([
            new Claim("organization_id", organizationId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
            new Claim("permission", "members.read"),
            new Claim("permission", "members.write")
        ], "test");
        var context = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } };
        return (new HonorsController(db) { ControllerContext = context },
            new MemberHonorsController(db) { ControllerContext = context },
            db, organizationId, administratorId, memberId);
    }

    /// <summary>Extrahiert die Feldfehler aus einer Validierungsantwort.</summary>
    private static IDictionary<string, string[]> ReadValidationErrors(IActionResult? result)
    {
        var objectResult = Assert.IsType<ObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        return problem.Errors;
    }

}
