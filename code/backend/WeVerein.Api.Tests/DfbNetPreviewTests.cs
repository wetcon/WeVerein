using System.Text;
using System.Text.Json;
using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Tests;

/// <summary>Prüft DFBNet-Vorschau und bestätigte Übernahme mit synthetischen Daten.</summary>
public sealed class DfbNetPreviewTests
{
    /// <summary>Migriert Nummern und eindeutige Altzuordnungen, ohne widersprüchliche Freifeldwerte zu überschreiben.</summary>
    [Fact]
    public async Task MemberNumberMigrationPreservesLegacyConflicts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261207123442_MemberHonors");
        var org = Guid.NewGuid(); var fieldId = Guid.NewGuid(); var first = Guid.NewGuid(); var second = Guid.NewGuid(); var deleted = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({org}, {"Verein"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO CustomFieldDefinitions (CustomFieldId, OrganizationId, EntityType, Label, FieldType, IsRequired, IsVisibleInPortal, SortOrder, IsDeleted) VALUES ({fieldId}, {org}, {"Member"}, {"Alte Mitgliedsnummer"}, {"Text"}, {false}, {false}, {0}, {false})");
        var existing = JsonSerializer.Serialize(new Dictionary<Guid, string> { [fieldId] = "bestehend" });
        foreach (var (member, values, isDeleted) in new[] { (first, "{}", false), (second, existing, false), (deleted, "{}", true) })
            await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted) VALUES ({member}, {org}, {"Person"}, {"Active"}, {values}, {"[]"}, {isDeleted})");
        foreach (var (member, number) in new[] { (first, "alt1"), (second, "alt2"), (second, "alt3"), (deleted, "alt4") })
            await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportIdentities (OrganizationId, ExternalNumber, MemberId, SourceData) VALUES ({org}, {number}, {member}, {"{}"})");
        await migrator.MigrateAsync();
        var members = await db.Members.OrderBy(item => item.MemberNumber).ToListAsync();
        Assert.Equal(new long?[] { 1, 2, 3 }, members.Select(item => item.MemberNumber));
        Assert.Equal(4, (await db.Organizations.SingleAsync()).NextMemberNumber);
        Assert.Equal("alt1", JsonSerializer.Deserialize<Dictionary<Guid, string>>(members.Single(item => item.MemberId == first).CustomFieldValues)![fieldId]);
        Assert.Equal("bestehend", JsonSerializer.Deserialize<Dictionary<Guid, string>>(members.Single(item => item.MemberId == second).CustomFieldValues)![fieldId]);
        Assert.Equal("alt4", JsonSerializer.Deserialize<Dictionary<Guid, string>>(members.Single(item => item.MemberId == deleted).CustomFieldValues)![fieldId]);
        var finding = Assert.Single(await db.DataQualityIssues.ToListAsync());
        Assert.Equal(second, finding.EntityId);
        Assert.Contains("alt2", finding.Description);
        Assert.Contains("alt3", finding.Description);
        Assert.Equal(4, await db.DfbNetImportIdentities.CountAsync());
    }

    /// <summary>Erzeugt bei der Migration ein fehlendes Freifeld und macht die alte Nummer im Wiederholungsimport nutzbar.</summary>
    [Fact]
    public async Task MigrationCreatesMissingOldNumberField()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261207123442_MemberHonors");
        var org = Guid.NewGuid(); var member = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({org}, {"Verein"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted, FirstName, LastName, BirthDate) VALUES ({member}, {org}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false}, {"Mia"}, {"Test"}, {"2000-01-01"})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportIdentities (OrganizationId, ExternalNumber, MemberId, SourceData) VALUES ({org}, {"alt42"}, {member}, {"{}"})");
        await migrator.MigrateAsync();
        var field = Assert.Single(await db.CustomFieldDefinitions.ToListAsync());
        Assert.Equal("alt42", JsonSerializer.Deserialize<Dictionary<Guid, string>>((await db.Members.SingleAsync()).CustomFieldValues)![field.CustomFieldId]);
        var preview = await new DfbNetPreviewService(db).PreviewAsync(org,
            new MemoryStream(Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\nalt42;Mia;Test;01.01.2000;Weg;Ort;12345")), default);
        Assert.Equal(member, Assert.Single(preview.Members).IdentityMemberId);
        Assert.Empty(await db.DataQualityIssues.ToListAsync());
    }

    /// <summary>Importiert leere und doppelte alte Nummern und verlangt bei mehrfachen Freifeldtreffern eine Zuordnung.</summary>
    [Fact]
    public async Task OldNumberIsOptionalAndDuplicateMatchesRequireManualDecision()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n" +
            "42;Mia;Test;01.01.2000;Weg;Ort;12345\n42;Kim;Test;01.01.2001;Weg;Ort;12345\n;Eva;Test;01.01.2002;Weg;Ort;12345");
        var preview = await service.PreviewAsync(org, actor, file, default);
        var result = await service.ImportAsync(org, actor, file, new(preview.Revision!, [new(2, "new", []), new(3, "new", []), new(4, "new", [])]), default);
        Assert.Equal(3, result.ImportedMembers);
        Assert.Equal(new long?[] { 1, 2, 3 }, (await db.Members.OrderBy(item => item.MemberNumber).Select(item => item.MemberNumber).ToListAsync()));
        db.ChangeTracker.Clear();
        var repeat = await service.PreviewAsync(org, actor, file, default);
        Assert.Null(repeat.Members[0].IdentityMemberId);
        Assert.Equal(2, repeat.Members[0].OldNumberMatches!.Count);
        Assert.Contains(repeat.Members[0].Errors, message => message.Contains("mehreren Mitgliedern"));
        var chosen = result.Members[0].MemberId!.Value;
        await service.ImportAsync(org, actor, file, new(repeat.Revision!, [new(2, chosen.ToString(), [])]), default);
        Assert.Equal(1, (await db.Members.SingleAsync(item => item.MemberId == chosen)).MemberNumber);
        db.ChangeTracker.Clear();
        var stale = await service.PreviewAsync(org, actor, file, default);
        var memberToEdit = await db.Members.SingleAsync(item => item.MemberId == chosen);
        var field = await db.CustomFieldDefinitions.SingleAsync();
        memberToEdit.CustomFieldValues = JsonSerializer.Serialize(new Dictionary<Guid, string> { [field.CustomFieldId] = "korrigiert" });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(org, actor, file, new(stale.Revision!, [new(2, chosen.ToString(), [])]), default));
        var noColumn = Encoding.UTF8.GetBytes("Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\nNeu;Test;01.01.2003;Weg;Ort;12345");
        var noNumber = await service.PreviewAsync(org, actor, noColumn, default);
        Assert.Equal(1, (await service.ImportAsync(org, actor, noColumn, new(noNumber.Revision!, [new(2, "new", [])]), default)).ImportedMembers);
        var longNumber = new string('x', 5001);
        var longFile = Encoding.UTF8.GetBytes($"Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n{longNumber};Lang;Test;01.01.2004;Weg;Ort;12345");
        var longPreview = await service.PreviewAsync(org, actor, longFile, default);
        var longResult = await service.ImportAsync(org, actor, longFile, new(longPreview.Revision!, [new(2, "new", [])]), default);
        db.ChangeTracker.Clear();
        var longRepeat = await service.PreviewAsync(org, actor, longFile, default);
        Assert.Equal(longResult.Members[0].MemberId, longRepeat.Members[0].IdentityMemberId);
    }

    /// <summary>Erhält abweichende Freifeldwerte und meldet den Konflikt vor und nach der bestätigten Zuordnung.</summary>
    [Fact]
    public async Task ExistingOldNumberIsNotOverwrittenByDifferentImportNumber()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var header = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n";
        var firstFile = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345");
        var firstPreview = await service.PreviewAsync(org, actor, firstFile, default);
        var imported = await service.ImportAsync(org, actor, firstFile, new(firstPreview.Revision!, [new(2, "new", [])]), default);
        db.ChangeTracker.Clear();
        var differentFile = Encoding.UTF8.GetBytes(header + "43;Mia;Test;01.01.2000;Weg;Ort;12345");
        var preview = await service.PreviewAsync(org, actor, differentFile, default);
        Assert.Contains(preview.Members[0].Errors, message => message.Contains("andere alte Mitgliedsnummer"));
        var memberId = imported.Members[0].MemberId!.Value;
        var result = await service.ImportAsync(org, actor, differentFile, new(preview.Revision!, [new(2, memberId.ToString(), [])]), default);
        Assert.Contains(result.Members[0].Issues, message => message.Contains("nicht überschrieben"));
        var field = await db.CustomFieldDefinitions.SingleAsync();
        Assert.Equal("42", JsonSerializer.Deserialize<Dictionary<Guid, string>>((await db.Members.SingleAsync()).CustomFieldValues)![field.CustomFieldId]);
    }

    /// <summary>Stellt ein anhand identischer Personendaten erkanntes Papierkorbmitglied nur nach Bestätigung wieder her.</summary>
    [Fact]
    public async Task ImportRestoresMatchingRecycledMemberOnlyAfterConfirmation()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n42;Mia;Test;01.01.2000;Weg;Ort;12345");
        var first = await service.PreviewAsync(organizationId, actorId, file, default);
        var result = await service.ImportAsync(organizationId, actorId, file, new(first.Revision!, [new(2, "new", [])]), default);
        var memberId = result.Members[0].MemberId!.Value;
        await new RecycleBinService(db).TrashAsync(organizationId, actorId, "Member", memberId, true, default);
        db.ChangeTracker.Clear();

        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        Assert.True(preview.Members[0].IdentityMemberInRecycleBin);
        Assert.Empty(preview.Members[0].Errors);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ImportAsync(organizationId, actorId, file, new(preview.Revision!, [new(2, memberId.ToString(), [])]), default));
        Assert.True((await db.Members.SingleAsync()).IsDeleted);
        var restored = await service.ImportAsync(organizationId, actorId, file,
            new(preview.Revision!, [new(2, memberId.ToString(), [], RestoreMember: true)]), default);
        Assert.Equal(memberId, Assert.Single(restored.Members).MemberId);
        Assert.False((await db.Members.SingleAsync()).IsDeleted);
        Assert.Empty(await db.RecycleBinEntries.ToListAsync());
        Assert.Contains(await db.AuditEntries.ToListAsync(), entry => entry.Action == "EntityRestored" && entry.EntityId == memberId);
    }

    /// <summary>Verhindert Wiederherstellungen bei abweichender Identität oder bereits vergebener E-Mail.</summary>
    [Fact]
    public async Task ImportDoesNotRestoreRecycledMemberWithIdentityOrEmailConflict()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;E-Mail\n42;Mia;Test;01.01.2000;Weg;Ort;12345;test@example.invalid");
        var first = await service.PreviewAsync(organizationId, actorId, file, default);
        var result = await service.ImportAsync(organizationId, actorId, file, new(first.Revision!, [new(2, "new", [])]), default);
        var memberId = result.Members[0].MemberId!.Value;
        await new RecycleBinService(db).TrashAsync(organizationId, actorId, "Member", memberId, true, default);
        db.ChangeTracker.Clear();

        var mismatch = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n42;Andere;Person;01.01.2000;Weg;Ort;12345");
        var mismatchPreview = await service.PreviewAsync(organizationId, actorId, mismatch, default);
        Assert.False(mismatchPreview.Members[0].IdentityMemberInRecycleBin);
        Assert.NotEmpty(mismatchPreview.Members[0].Errors);

        db.Members.Add(new Member { MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", Status = "Active", PrimaryEmail = "test@example.invalid" });
        await db.SaveChangesAsync();
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(organizationId, actorId, file,
            new(preview.Revision!, [new(2, memberId.ToString(), [], RestoreMember: true)]), default));
        db.ChangeTracker.Clear();
        Assert.True((await db.Members.SingleAsync(item => item.MemberId == memberId)).IsDeleted);
        Assert.Single(await db.RecycleBinEntries.ToListAsync());
    }

    /// <summary>Ergänzt importierte Ehrungen idempotent und schützt Änderungen nach der Vorschau.</summary>
    [Fact]
    public async Task ImportMergesHonorsWithoutDuplicatesAndChecksPreviewVersion()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid(); var memberId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        var initialHonors = new[]
        {
            new Honor { HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehrenmitglied" },
            new Honor { HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Vorhanden" }
        };
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active",
            FirstName = "Mia", LastName = "Test", BirthDate = new DateOnly(2000, 1, 1),
            Address = new MemberAddress { Street = "Weg", City = "Ort", PostalCode = "12345" }
        });
        db.Honors.AddRange(initialHonors);
        db.MemberHonors.AddRange(initialHonors.Select(honor => new MemberHonor
        {
            MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId, HonorId = honor.HonorId
        }));
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        const string header = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Ehrungen\n";
        var file = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;\" ehrenmitglied ; Silber\r\nGold; Silber \"");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        var request = new DfbNetImportRequest(preview.Revision!, [new(2, memberId.ToString(), [])]);
        var between = new Honor { HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Zwischenzeitlich" };
        db.Honors.Add(between);
        db.MemberHonors.Add(new MemberHonor
        {
            MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId, HonorId = between.HonorId
        });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(organizationId, actorId, file, request, default));
        db.ChangeTracker.Clear();

        preview = await service.PreviewAsync(organizationId, actorId, file, default);
        await service.ImportAsync(organizationId, actorId, file, new(preview.Revision!, [new(2, memberId.ToString(), [])]), default);
        db.ChangeTracker.Clear();
        var expected = new[] { "Ehrenmitglied", "Gold", "Silber", "Vorhanden", "Zwischenzeitlich" };
        async Task<string[]> MemberHonorNamesAsync() =>
            (await (from assignment in db.MemberHonors.AsNoTracking()
                join honor in db.Honors.AsNoTracking() on assignment.HonorId equals honor.HonorId
                where assignment.OrganizationId == organizationId && assignment.MemberId == memberId
                orderby honor.Name
                select honor.Name).ToListAsync()).ToArray();
        Assert.Equal(expected, await MemberHonorNamesAsync());
        Assert.Equal(expected, (await db.Honors.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name).Select(item => item.Name).ToListAsync()).ToArray());
        Assert.All(await db.MemberHonors.AsNoTracking().ToListAsync(), item => Assert.Null(item.AwardedAt));

        var repeat = await service.PreviewAsync(organizationId, actorId, file, default);
        await service.ImportAsync(organizationId, actorId, file, new(repeat.Revision!, [new(2, memberId.ToString(), [])]), default);
        db.ChangeTracker.Clear();
        Assert.Equal(expected, await MemberHonorNamesAsync());

        var emptyFile = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;");
        var emptyPreview = await service.PreviewAsync(organizationId, actorId, emptyFile, default);
        await service.ImportAsync(organizationId, actorId, emptyFile, new(emptyPreview.Revision!, [new(2, memberId.ToString(), [])]), default);
        db.ChangeTracker.Clear();
        Assert.Equal(expected, await MemberHonorNamesAsync());
    }

    /// <summary>Ermittelt den frühesten Abteilungseintritt und nutzt andernfalls das Eintrittsdatum der Datei.</summary>
    [Fact]
    public async Task ImportUsesEarliestDepartmentEntryIncludingUnselectedHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var header = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Eintrittsdatum;Abteilung_1;Abteilungseintritt_1;Abteilung_2;Abteilungseintritt_2;Abteilungsaustritt_2\n";
        var file = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;01.01.1990;Tennis;01.01.2020;Fußball;01.02.2010;01.01.2015");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        var result = await service.ImportAsync(organizationId, actorId, file, new(preview.Revision!,
            [new(2, "new", [], [new(0, "new", true), new(1, "skip", true)])]), default);
        var memberId = result.Members[0].MemberId!.Value;
        Assert.Equal(new DateOnly(2010, 2, 1), (await db.Members.SingleAsync()).EntryDate);

        db.ChangeTracker.Clear();
        var fallbackFile = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;02.03.2005;Tennis;ungültig;;;");
        var fallbackPreview = await service.PreviewAsync(organizationId, actorId, fallbackFile, default);
        var fallback = await service.ImportAsync(organizationId, actorId, fallbackFile, new(fallbackPreview.Revision!,
            [new(2, memberId.ToString(), [], [new(0, "skip", true)])]), default);
        Assert.Equal(new DateOnly(2005, 3, 2), (await db.Members.SingleAsync()).EntryDate);
        Assert.Contains(fallback.Members[0].Issues, issue => issue.Contains("Abteilungseintritt_1"));

        db.ChangeTracker.Clear();
        var missingFile = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;;;;;;");
        var missingPreview = await service.PreviewAsync(organizationId, actorId, missingFile, default);
        await service.ImportAsync(organizationId, actorId, missingFile, new(missingPreview.Revision!,
            [new(2, memberId.ToString(), [])]), default);
        Assert.Equal(new DateOnly(2005, 3, 2), (await db.Members.SingleAsync()).EntryDate);
    }

    /// <summary>Übernimmt bestätigte Mitglieder und offene Beitragsgruppen und erkennt einen Wiederholungsimport.</summary>
    [Fact]
    public async Task ImportCreatesIncompleteContributionAndRepeatsWithoutDuplicates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1;Betrag_1_1;Intervall_1_1;Telefon;Mobil\n" +
            "42;Mia;Beispiel;01.01.2000;Weg 1;Ort;12345;Fußball;Erwachsene;10,00;monatlich;01234;05678");
        var firstPreview = await service.PreviewAsync(organizationId, actorId, file, default);
        Assert.Equal(10m, Assert.Single(Assert.Single(firstPreview.Members[0].Departments).Contributions).AnnualAmountSuggestion);
        var result = await service.ImportAsync(organizationId, actorId, file, new(firstPreview.Revision!,
            [new(2, "new", [new(0, 0, "new", false)])]), default);

        Assert.Equal(1, result.ImportedMembers);
        Assert.Equal("01234", (await db.Members.SingleAsync()).Phone);
        Assert.Equal("05678", (await db.Members.SingleAsync()).Mobile);
        var group = Assert.Single(await db.ContributionGroups.ToListAsync());
        Assert.Null(group.AnnualAmount);
        Assert.Equal(10m, group.SourceAmount);
        Assert.Equal("jährlich", group.SourceInterval);
        Assert.False(group.IsActive);
        var assignment = Assert.Single(await db.ContributionGroupAssignments.ToListAsync());
        Assert.Null(assignment.AnnualAmountAtAssignment);
        Assert.Equal(group.ContributionGroupId, assignment.ContributionGroupId);
        var oldField = Assert.Single(await db.CustomFieldDefinitions.ToListAsync());
        Assert.Equal("42", JsonSerializer.Deserialize<Dictionary<Guid, string>>((await db.Members.SingleAsync()).CustomFieldValues)![oldField.CustomFieldId]);
        Assert.Equal(1, (await db.Members.SingleAsync()).MemberNumber);

        db.ChangeTracker.Clear();
        var repeatPreview = await service.PreviewAsync(organizationId, actorId, file, default);
        Assert.Equal(result.Members[0].MemberId, repeatPreview.Members[0].IdentityMemberId);
        var repeat = await service.ImportAsync(organizationId, actorId, file, new(repeatPreview.Revision!,
            [new(2, result.Members[0].MemberId!.Value.ToString(), [new(0, 0, group.ContributionGroupId.ToString(), false)])]), default);
        Assert.Equal(1, repeat.ImportedMembers);
        Assert.Single(await db.Members.ToListAsync());
        Assert.Equal(1, (await db.Members.SingleAsync()).MemberNumber);
        Assert.Single(await db.ContributionGroups.ToListAsync());
        Assert.Single(await db.ContributionGroupAssignments.ToListAsync());
        Assert.Equal(2, await db.DfbNetImportSources.CountAsync());

        db.ChangeTracker.Clear();
        var secondFile = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1;Betrag_1_1;Intervall_1_1\n" +
            "43;Tom;Beispiel;01.01.2001;Weg 2;Ort;12345;Fußball;Erwachsene;10,00;monatlich");
        var secondPreview = await service.PreviewAsync(organizationId, actorId, secondFile, default);
        await service.ImportAsync(organizationId, actorId, secondFile, new(secondPreview.Revision!,
            [new(2, "new", [new(0, 0, group.ContributionGroupId.ToString(), false)])]), default);
        Assert.Single(await db.ContributionGroups.ToListAsync());
        Assert.Equal(2, await db.ContributionGroupAssignments.CountAsync());
    }

    /// <summary>Trennt oder vereinigt gleichnamige Abteilungsbeiträge entsprechend der bestätigten Auswahl.</summary>
    [Theory]
    [InlineData("new", 2)]
    [InlineData("new-shared", 1)]
    public async Task ImportSameNamedContributionsFollowsExplicitChoice(string choice, int expectedGroups)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1;Abteilung_2;Beitragsbezeichnung_2_1\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;Fußball;Erwachsene;Tennis;Erwachsene");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        await service.ImportAsync(organizationId, actorId, file, new(revision,
            [new(2, "new", [new(0, 0, choice, false), new(1, 0, choice, false)])]), default);
        Assert.Equal(expectedGroups, await db.ContributionGroups.CountAsync());
        Assert.Equal(expectedGroups, await db.ContributionGroupAssignments.CountAsync());
        if (expectedGroups == 2) Assert.Contains(await db.ContributionGroups.ToListAsync(), group => group.Name == "Erwachsene (Tennis)");
        var repeat = await service.PreviewAsync(organizationId, actorId, file, default);
        Assert.Equal(expectedGroups == 2 ? 2 : 1, repeat.Members[0].Departments[1].Contributions[0].Matches.Count);
    }

    /// <summary>Verweigert die Übernahme, wenn sich Daten oder Datei seit der Vorschau geändert haben.</summary>
    [Fact]
    public async Task ImportRejectsStalePreviewAndModifiedFile()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n42;Mia;Beispiel;01.01.2000;Weg;Ort;12345");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        var request = new DfbNetImportRequest(revision, [new(2, "new", [])]);
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(organizationId, Guid.NewGuid(), file, request, default));
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(organizationId, actorId, [.. file, 32], request, default));
        db.Members.Add(new Member { MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", Status = "Active", FirstName = "Neu" });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(organizationId, actorId, file, request, default));
        Assert.Empty(await db.DfbNetImportIdentities.ToListAsync());
    }

    /// <summary>Verhindert das Überschreiben seit der Vorschau geänderter Telefonnummern.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportRejectsPhoneChangesAfterPreview(bool changeMobile)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var member = new Member { MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person",
            Status = "Active", FirstName = "Mia", LastName = "Beispiel", BirthDate = new DateOnly(2000, 1, 1),
            Phone = "111", Mobile = "222" };
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.Members.Add(member);
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Telefon;Mobil\n42;Mia;Beispiel;01.01.2000;Weg;Ort;12345;111;222");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        if (changeMobile) member.Mobile = "333"; else member.Phone = "333";
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(organizationId, actorId, file,
            new(revision, [new(2, member.MemberId.ToString(), [])]), default));
        db.ChangeTracker.Clear();
        var saved = await db.Members.SingleAsync();
        Assert.Equal("333", changeMobile ? saved.Mobile : saved.Phone);
    }

    /// <summary>Speichert unvollständige neue Mitglieder als Entwurf statt als vollständiges Profil.</summary>
    [Fact]
    public async Task ImportStoresIncompleteMemberAsDraft()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n42;Mia;Beispiel;01.01.2000;;Ort;12345");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        var result = await service.ImportAsync(organizationId, actorId, file, new(revision, [new(2, "new", [])]), default);
        Assert.Equal(0, result.ImportedMembers);
        Assert.Single(await db.DfbNetImportDrafts.ToListAsync());
        Assert.Empty(await db.Members.ToListAsync());
        Assert.Contains("Entwurf", Assert.Single(result.Members).Issues[0]);
    }

    /// <summary>Prüft doppelte externe Nummern nur unter den tatsächlich ausgewählten Personen.</summary>
    [Fact]
    public async Task ImportIgnoresDuplicateNumbersInUnselectedRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345\n1;Tom;Test;01.01.2001;Weg;Ort;12345");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        var result = await service.ImportAsync(organizationId, actorId, file, new(revision, [new(2, "new", [])]), default);
        Assert.Equal(1, result.ImportedMembers);
        Assert.Equal("Mia", Assert.Single(await db.Members.ToListAsync()).FirstName);
    }

    /// <summary>Übernimmt nur bestätigte aktuelle oder ausgewählte zukünftige Abteilungen und vermeidet Duplikate.</summary>
    [Fact]
    public async Task ImportDepartmentsRespectsPeriodsAndRepeatedImport()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Abteilungseintritt_1;Abteilungsaustritt_1;Abteilung_2;Abteilungseintritt_2;Abteilung_3;Abteilungseintritt_3;Abteilung_4;Abteilungseintritt_4;Abteilungsaustritt_4\n" +
            "42;Mia;Beispiel;01.01.2000;Weg;Ort;12345;Aktuell;01.01.2020;01.01.2098;Zukunft;01.01.2099;Nicht gewählt;01.01.2099;Beendet;01.01.2000;01.01.2001");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        var choices = new DfbNetDepartmentDecision[] { new(0, "new", false), new(1, "new", true), new(2, "new", false), new(3, "new", true) };
        var result = await service.ImportAsync(organizationId, actorId, file, new(revision, [new(2, "new", [], choices)]), default);
        var groups = await db.Groups.OrderBy(item => item.Name).ToListAsync();
        Assert.Equal(
            new[] { "Aktuell", "Beendet", "Hauptverein", "Nicht gewählt", "Zukunft" },
            groups.Select(item => item.Name));
        var mainGroupId = groups.Single(group => group.IsMainGroup).GroupId;
        var assignmentRows = await db.GroupAssignments
            .Where(item => item.GroupId != mainGroupId)
            .OrderBy(item => item.ValidFrom).ToListAsync();
        Assert.Equal(2, assignmentRows.Count);
        Assert.Equal(new DateOnly(2020, 1, 1), assignmentRows[0].ValidFrom);
        Assert.Equal(new DateOnly(2098, 1, 1), assignmentRows[0].ValidUntil);
        Assert.Equal(new DateOnly(2099, 1, 1), assignmentRows[1].ValidFrom);
        Assert.Equal("[]", (await db.Members.SingleAsync()).GroupIds);
        var controller = new MemberProfilesController(db) { ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("organization_id", organizationId.ToString()), new Claim(ClaimTypes.NameIdentifier, actorId.ToString())], "test")) }
        } };
        var profile = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>(
            (await controller.GetMember(result.Members[0].MemberId!.Value, default)).Result).Value);
        Assert.Equal(new[] { groups[0].GroupId }, profile.GroupIds);
        db.ChangeTracker.Clear();
        var repeat = await service.PreviewAsync(organizationId, actorId, file, default);
        var repeatChoices = new DfbNetDepartmentDecision[] { new(0, groups[0].GroupId.ToString(), false), new(1, groups[4].GroupId.ToString(), true), new(2, "skip", false), new(3, "skip", false) };
        await service.ImportAsync(organizationId, actorId, file, new(repeat.Revision!, [new(2, result.Members[0].MemberId!.Value.ToString(), [], repeatChoices)]), default);
        Assert.Equal(2, await db.GroupAssignments
            .CountAsync(item => item.GroupId != mainGroupId));
    }

    /// <summary>Ordnet explizit bestätigte externe und gleichzeitig importierte zahlende Personen zu.</summary>
    [Fact]
    public async Task ImportAssignsExternalAndImportedPayers()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;Extern\n2;Tom;Test;01.01.2000;Weg;Ort;12345;Kim\n3;Kim;Test;01.01.2000;Weg;Ort;12345;");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        var result = await service.ImportAsync(organizationId, actorId, file, new(revision,
            [new(2, "new", [], Payer: new("new-external", "Externer Zahler")),
             new(3, "new", [], Payer: new("row:4")), new(4, "new", [], Payer: new("keep"))]), default);
        var external = Assert.Single(await db.ExternalPayers.ToListAsync());
        var assignments = await db.ContributionPayerAssignments.ToListAsync();
        Assert.Equal(external.ExternalPayerId, assignments.Single(item => item.MemberId == result.Members[0].MemberId).ExternalPayerId);
        Assert.Equal(result.Members[2].MemberId, assignments.Single(item => item.MemberId == result.Members[1].MemberId).PayerMemberId);
    }

    /// <summary>Prüft vollständige Namensbestandteile sowie die Vorrangstellung einer ausdrücklichen Mitgliedsverknüpfung.</summary>
    [Theory]
    [InlineData("ja", "Beispiel, MIA", "", true)]
    [InlineData("ja", "", "Kontoinhaber: Mia Beispiel", true)]
    [InlineData("Mia Beispiel", "", "", true)]
    [InlineData("Mia Beispiel", "", "Andere Person", true)]
    [InlineData("Andere Person", "", "Mia Beispiel", false)]
    [InlineData("ja", "Mia Beispielmann", "", false)]
    [InlineData("ja", "Mia", "", false)]
    [InlineData("ja", "99", "Mia Beispiel", false)]
    [InlineData("", "", "Mia Beispiel", false)]
    public async Task PreviewRecognizesSelfPayerOnlyWithBothNames(string flag, string link, string holder, bool expected)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        await db.SaveChangesAsync();
        var csv = "Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Mitglied;Abweichender Zahler Kontoinhaber\n" +
            $"Mia;Beispiel;01.01.2000;Weg;Ort;12345;{flag};{link};{holder}";
        var preview = await new DfbNetPreviewService(db).PreviewAsync(org, new MemoryStream(Encoding.UTF8.GetBytes(csv)), default);
        var row = Assert.Single(preview.Members);
        Assert.Equal(expected, row.PayerIsSelf);
        Assert.Empty(row.Errors);
    }

    /// <summary>Übernimmt Selbstzahlung samt Bank und Mandat selbst bei abweichender oder fehlender Zahlerentscheidung.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportSelfPayerDoesNotCreateOrKeepExternalPayer(bool omitDecision)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid(); var memberId = Guid.NewGuid(); var externalId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = org, MemberType = "Person", Status = "Active",
            FirstName = "Mia", LastName = "Beispiel", BirthDate = new DateOnly(2000, 1, 1) });
        db.ExternalPayers.Add(new ExternalPayer { ExternalPayerId = externalId, OrganizationId = org, Name = "Bisheriger Zahler" });
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment { OrganizationId = org, MemberId = memberId, ExternalPayerId = externalId });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Kontoinhaber;Abweichender Zahler IBAN;Mandatsreferenz\n" +
            "Mia;Beispiel;01.01.2000;Weg;Ort;12345;ja;Beispiel, Mia;DE89370400440532013000;REF-SELF");
        var preview = await service.PreviewAsync(org, actor, file, default);
        Assert.True(Assert.Single(preview.Members).PayerIsSelf);
        var result = await service.ImportAsync(org, actor, file, new(preview.Revision!,
            [new(2, memberId.ToString(), [], Payer: omitDecision ? null : new("new-external", "Mia Beispiel"), Payment: new(false, true, true))]), default);
        Assert.Equal(0, result.ErrorCount);
        Assert.Empty(await db.ContributionPayerAssignments.ToListAsync());
        Assert.Single(await db.ExternalPayers.ToListAsync());
        var account = Assert.Single(await db.MemberBankAccounts.ToListAsync());
        var mandate = Assert.Single(await db.DirectDebitMandates.ToListAsync());
        Assert.Equal(memberId, account.PayerMemberId);
        Assert.Null(account.ExternalPayerId);
        Assert.Equal(memberId, mandate.PayerMemberId);
        Assert.Null(mandate.ExternalPayerId);
    }

    /// <summary>Behandelt den eigenen Kontoinhabernamen ohne weitere Bankdaten nicht als unvollständige Bankverbindung.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportSelfPayerWithOnlyAccountHolderHasNoBankError(bool selectBank)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Kontoinhaber\n" +
            "Mia;Beispiel;01.01.2000;Weg;Ort;12345;ja;Mia Beispiel");
        var preview = await service.PreviewAsync(org, actor, file, default);
        var result = await service.ImportAsync(org, actor, file, new(preview.Revision!,
            [new(2, "new", [], Payment: new(false, selectBank, false))]), default);
        Assert.Equal(0, result.ErrorCount);
        Assert.Empty(await db.MemberBankAccounts.ToListAsync());
        Assert.Empty(await db.ExternalPayers.ToListAsync());
        Assert.Empty(await db.ContributionPayerAssignments.ToListAsync());
    }

    /// <summary>Meldet eine unvollständige Bankverbindung, wenn der Kontoinhaber trotz Selbstzahlung eine andere Person ist.</summary>
    [Fact]
    public async Task ImportSelfPayerWithOtherAccountHolderReportsMissingBankDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Kontoinhaber\n" +
            "Mia;Beispiel;01.01.2000;Weg;Ort;12345;Mia Beispiel;Andere Person");
        var preview = await service.PreviewAsync(org, actor, file, default);
        var result = await service.ImportAsync(org, actor, file, new(preview.Revision!,
            [new(2, "new", [], Payment: new(false, true, false))]), default);
        Assert.Contains(result.Members[0].Issues, issue => issue.Contains("Eine IBAN fehlt"));
        Assert.Empty(await db.ExternalPayers.ToListAsync());
    }

    /// <summary>Importiert einen abweichenden Kontoinhaber ohne Zahlerverknüpfung als Bankangabe des Mitglieds.</summary>
    [Fact]
    public async Task ImportKeepsAccountHolderIndependentFromPayerAssignment()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abweichender Zahler IBAN;Abweichender Zahler Kontoinhaber\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;DE89370400440532013000;Andere Person");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        Assert.Null(Assert.Single(preview.Members).Payer);

        var result = await service.ImportAsync(organizationId, actorId, file, new(preview.Revision!,
            [new(2, "new", [], Payer: new("keep"), Payment: new(false, true, false))]), default);
        var memberId = Assert.Single(result.Members).MemberId!.Value;
        var account = Assert.Single(await db.MemberBankAccounts.ToListAsync());
        Assert.Equal(memberId, account.PayerMemberId);
        Assert.Null(account.ExternalPayerId);
        Assert.Equal("Andere Person", account.AccountHolder);
        Assert.Empty(await db.ExternalPayers.ToListAsync());
        Assert.Empty(await db.ContributionPayerAssignments.ToListAsync());
        Assert.DoesNotContain(result.Members[0].Issues, issue => issue.Contains("kein abweichender Zahler", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Verwendet einen neu angelegten externen Zahler für mehrere Importzeilen gemeinsam.</summary>
    [Fact]
    public async Task ImportReusesExternalPayerCreatedInSameImport()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345\n2;Tom;Test;01.01.2000;Weg;Ort;12345");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        await service.ImportAsync(organizationId, actorId, file, new(revision,
            [new(2, "new", [], Payer: new("new-external", "Externer Zahler")),
             new(3, "new", [], Payer: new("new-external", "Externer Zahler"))]), default);
        var payer = Assert.Single(await db.ExternalPayers.ToListAsync());
        var assignments = await db.ContributionPayerAssignments.ToListAsync();
        Assert.Equal(2, assignments.Count);
        Assert.All(assignments, item => Assert.Equal(payer.ExternalPayerId, item.ExternalPayerId));
    }

    /// <summary>Verwirft einen Import vollständig, wenn seine bestätigten Zahler eine Zahlungskette erzeugen würden.</summary>
    [Fact]
    public async Task ImportRejectsPayerChainsAcrossNewRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345\n2;Tom;Test;01.01.2000;Weg;Ort;12345\n3;Kim;Test;01.01.2000;Weg;Ort;12345");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        await Assert.ThrowsAsync<ContributionPayerConflictException>(() => service.ImportAsync(organizationId, actorId, file, new(revision,
            [new(2, "new", [], Payer: new("row:3")), new(3, "new", [], Payer: new("row:4")), new(4, "new", [])]), default));
        db.ChangeTracker.Clear();
        Assert.Empty(await db.Members.ToListAsync());
        Assert.Empty(await db.ContributionPayerAssignments.ToListAsync());
    }

    /// <summary>Ordnet eine bestätigte Bankverbindung und das aktive Mandat dem externen Zahler zu.</summary>
    [Fact]
    public async Task ImportAssignsMandateAndBankDataToSelectedPayer()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler IBAN;Abweichender Zahler Kontoinhaber;Mandatsreferenz;Mandatsmerkmal;Unterschriftsdatum\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;Extern;DE89370400440532013000;Test Zahler;REF-1;unbekannt;01.01.2020");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        var result = await service.ImportAsync(organizationId, actorId, file, new(revision,
            [new(2, "new", [], Payer: new("new-external", "Test Zahler"), Payment: new(false, true, true))]), default);
        var payer = Assert.Single(await db.ExternalPayers.ToListAsync());
        var account = Assert.Single(await db.MemberBankAccounts.ToListAsync());
        var mandate = Assert.Single(await db.DirectDebitMandates.ToListAsync());
        Assert.Equal(payer.ExternalPayerId, account.ExternalPayerId);
        Assert.Equal(payer.ExternalPayerId, mandate.ExternalPayerId);
        Assert.Equal(account.MemberBankAccountId, mandate.MemberBankAccountId);
        Assert.Equal("Active", mandate.Status);
        Assert.Equal(new DateOnly(DateTime.UtcNow.Year, 1, 1), mandate.ValidFrom);
        Assert.True(mandate.RequiresReview);
        Assert.Equal("unbekannt", mandate.SourceIndicator);
        Assert.Contains(result.Members[0].Issues, issue => issue.Contains("Mandatsmerkmal"));
        Assert.All(await db.AuditEntries.ToListAsync(), entry => Assert.DoesNotContain(account.Iban!, entry.ChangeSummary));
        var details = new DfbNetPaymentDetailsService(db);
        Assert.Null(await details.GetAsync(Guid.NewGuid(), result.Members[0].MemberId!.Value, default));
        var ownDetails = (await details.GetAsync(organizationId, result.Members[0].MemberId!.Value, default))!;
        Assert.Equal(account.Iban, Assert.Single(ownDetails.Accounts).Iban);
        Assert.Equal("REF-1", Assert.Single(ownDetails.Mandates).Reference);
        Assert.Equal(account.Iban, Assert.Single(ownDetails.Sources).Fields["Abweichender Zahler IBAN"]);

        db.ChangeTracker.Clear();
        var repeatFile = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Mandatsreferenz\n1;Mia;Test;01.01.2000;Weg;Ort;12345;REF-1");
        var repeat = await service.PreviewAsync(organizationId, actorId, repeatFile, default);
        await service.ImportAsync(organizationId, actorId, repeatFile, new(repeat.Revision!,
            [new(2, result.Members[0].MemberId!.Value.ToString(), [], Payer: new("keep"), Payment: new(false, false, true))]), default);
        Assert.Single(await db.MemberBankAccounts.ToListAsync());
        Assert.Equal(account.MemberBankAccountId, (await db.DirectDebitMandates.SingleAsync()).MemberBankAccountId);
    }

    /// <summary>Schützt Finanzkorrekturen durch Einzelbestätigung, Organisationsgrenzen, Versionsprüfung und Referenzschutz.</summary>
    [Fact]
    public async Task PaymentCorrectionsRequireConfirmationAndCurrentVersion()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid(); var member = Guid.NewGuid();
        var accountId = Guid.NewGuid(); var mandateId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        db.Members.Add(new Member { MemberId = member, OrganizationId = org, MemberType = "Person", Status = "Active" });
        db.MemberBankAccounts.Add(new MemberBankAccount { MemberBankAccountId = accountId, OrganizationId = org,
            PayerMemberId = member, Iban = "DE89370400440532013000", BankName = "Alt" });
        db.DirectDebitMandates.Add(new DirectDebitMandate { DirectDebitMandateId = mandateId, OrganizationId = org,
            PayerMemberId = member, MemberBankAccountId = accountId, MandateReference = "REF", Status = "Active" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new DfbNetPaymentDetailsService(db);
        var details = (await service.GetAsync(org, member, default))!;
        var accountVersion = Assert.Single(details.Accounts).Version;
        var mandateVersion = Assert.Single(details.Mandates).Version;
        await Assert.ThrowsAsync<ArgumentException>(() => service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(accountVersion, "bankName", "Neu", false), default));
        Assert.False(await service.CorrectAsync(Guid.NewGuid(), actor, member, "accounts", accountId,
            new(accountVersion, "bankName", "Neu", true), default));
        Assert.True(await service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(accountVersion, "bankName", "Neu", true), default));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(accountVersion, "bankName", "Veraltet", true), default));
        db.ChangeTracker.Clear();
        var updated = (await service.GetAsync(org, member, default))!;
        Assert.Equal("Neu", Assert.Single(updated.Accounts).BankName);
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(Assert.Single(updated.Accounts).Version, "delete", null, true), default));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(Assert.Single(updated.Accounts).Version, "iban", "DE89370400440532013000", true), default));
        db.ChangeTracker.Clear();
        Assert.True(await service.CorrectAsync(org, actor, member, "mandates", mandateId,
            new(mandateVersion, "requiresReview", "true", true), default));
        db.ChangeTracker.Clear();
        var reviewing = (await service.GetAsync(org, member, default))!;
        Assert.True(await service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(Assert.Single(reviewing.Accounts).Version, "iban", "DE75 5121 0800 1245 1261 99", true), default));
        db.ChangeTracker.Clear();
        var afterAccountChange = (await service.GetAsync(org, member, default))!;
        Assert.Equal("DE75512108001245126199", Assert.Single(afterAccountChange.Accounts).Iban);
        mandateVersion = Assert.Single(afterAccountChange.Mandates).Version;
        Assert.True(await service.CorrectAsync(org, actor, member, "mandates", mandateId,
            new(mandateVersion, "sourceIndicator", "geprüft", true), default));
        db.ChangeTracker.Clear();
        var refreshed = (await service.GetAsync(org, member, default))!;
        Assert.Equal("geprüft", Assert.Single(refreshed.Mandates).SourceIndicator);
        await db.DirectDebitMandates.Where(item => item.DirectDebitMandateId == mandateId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.AuthorizationEvidence, "Nachweis"));
        var evidenced = (await service.GetAsync(org, member, default))!;
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.CorrectAsync(org, actor, member, "mandates", mandateId,
            new(Assert.Single(evidenced.Mandates).Version, "delete", null, true), default));
        db.ChangeTracker.Clear();
        await db.DirectDebitMandates.Where(item => item.DirectDebitMandateId == mandateId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.AuthorizationEvidence, (string?)null));
        Assert.True(await service.CorrectAsync(org, actor, member, "mandates", mandateId,
            new(Assert.Single(refreshed.Mandates).Version, "delete", null, true), default));
        db.ChangeTracker.Clear();
        Assert.True(await service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(Assert.Single(refreshed.Accounts).Version, "delete", null, true), default));
        Assert.Empty(await db.MemberBankAccounts.ToListAsync());
        Assert.Empty(await db.DirectDebitMandates.ToListAsync());
        Assert.All(await db.AuditEntries.ToListAsync(), entry =>
        {
            Assert.DoesNotContain("DE89370400440532013000", entry.ChangeSummary);
            Assert.DoesNotContain("REF", entry.ChangeSummary);
        });
    }

    /// <summary>Übernimmt keine ungültige IBAN und verwirft veraltete Finanzvorschauen.</summary>
    [Fact]
    public async Task ImportRejectsInvalidIbanAndStaleFinanceState()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid(); var payerId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.ExternalPayers.Add(new ExternalPayer { ExternalPayerId = payerId, OrganizationId = organizationId, Name = "Extern" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;IBAN;Mandatsreferenz\n1;Mia;Test;01.01.2000;Weg;Ort;12345;DE001234;REF-1");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        db.DirectDebitMandates.Add(new DirectDebitMandate { DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId,
            ExternalPayerId = payerId, MandateReference = "Andere", Status = "Active" });
        await db.SaveChangesAsync();
        var request = new DfbNetImportRequest(revision, [new(2, "new", [], Payment: new(true, false, true))]);
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.ImportAsync(organizationId, actorId, file, request, default));
        revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        var result = await service.ImportAsync(organizationId, actorId, file, request with { Revision = revision }, default);
        Assert.Empty(await db.MemberBankAccounts.ToListAsync());
        var mandate = await db.DirectDebitMandates.SingleAsync(item => item.MandateReference == "REF-1");
        Assert.True(mandate.RequiresReview);
        Assert.Contains(result.Members[0].Issues, issue => issue.Contains("IBAN"));
    }

    /// <summary>Ignoriert Bankleitzahl und Kontonummer ohne IBAN und markiert das Mandat zur Prüfung.</summary>
    [Fact]
    public async Task ImportLegacyAccountWithoutIbanIsRejectedAndMarkedForReview()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Bankleitzahl;Kontonummer;Mandatsreferenz\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;37040044;532013000;REF-1");
        var preview = await service.PreviewAsync(org, actor, file, default);
        var result = await service.ImportAsync(org, actor, file, new(preview.Revision!,
            [new(2, "new", [], Payment: new(true, false, true))]), default);
        Assert.Empty(await db.MemberBankAccounts.ToListAsync());
        Assert.True(Assert.Single(await db.DirectDebitMandates.ToListAsync()).RequiresReview);
        Assert.Contains(result.Members[0].Issues, issue => issue.Contains("Eine IBAN fehlt"));
        db.ChangeTracker.Clear();
        var repeat = await service.PreviewAsync(org, actor, file, default);
        var repeated = await service.ImportAsync(org, actor, file, new(repeat.Revision!,
            [new(2, result.Members[0].MemberId!.Value.ToString(), [], Payment: new(true, false, true))]), default);
        Assert.Empty(await db.MemberBankAccounts.ToListAsync());
        Assert.Single(await db.DirectDebitMandates.ToListAsync());
        Assert.Contains(repeated.Members[0].Issues, issue => issue.Contains("Eine IBAN fehlt"));
        var details = (await new DfbNetPaymentDetailsService(db).GetAsync(org, result.Members[0].MemberId!.Value, default))!;
        Assert.Empty(details.Accounts);
    }

    /// <summary>Erhält vorhandene Bankverbindungen und verknüpfte Mandate beim Upgrade der SQLite-Datenbank.</summary>
    [Fact]
    public async Task LegacyBankMigrationPreservesExistingMandates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261206121159_MemberCsvImportIdentity");
        var org = Guid.NewGuid(); var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid(); var mandateId = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({org}, {"Verein"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted) VALUES ({memberId}, {org}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO MemberBankAccounts (MemberBankAccountId, OrganizationId, PayerMemberId, Iban) VALUES ({accountId}, {org}, {memberId}, {"DE89370400440532013000"})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DirectDebitMandates (DirectDebitMandateId, OrganizationId, PayerMemberId, MemberBankAccountId, MandateReference, Status, RequiresReview) VALUES ({mandateId}, {org}, {memberId}, {accountId}, {"REF"}, {"Active"}, {false})");
        await migrator.MigrateAsync();
        Assert.Equal("DE89370400440532013000", (await db.MemberBankAccounts.SingleAsync()).Iban);
        Assert.Equal(accountId, (await db.DirectDebitMandates.SingleAsync()).MemberBankAccountId);
    }

    /// <summary>Bearbeitet und löscht Entwürfe nur mit aktueller Version und innerhalb des eigenen Vereins.</summary>
    [Fact]
    public async Task DraftUpdatesAndDeletesRequireCurrentVersionAndOrganization()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid(); var draftId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.DfbNetImportDrafts.Add(new DfbNetImportDraft { DfbNetImportDraftId = draftId, OrganizationId = organizationId,
            ExternalNumber = "42", SourceData = "{\"mitglieds-nr\":\"42\",\"Vorname\":\"Mia\",\"IBAN\":\"DE001234\"}",
            Issues = "[\"Straße fehlt\"]" });
        await db.SaveChangesAsync();
        var service = new DfbNetDraftService(db);
        Assert.Null(await service.GetAsync(Guid.NewGuid(), draftId, default));
        var draft = (await service.GetAsync(organizationId, draftId, default))!;
        var changed = new Dictionary<string, string>(draft.Fields) { ["Straße"] = "Weg 1" };
        var updated = (await service.UpdateAsync(organizationId, actorId, draftId, new(draft.Version, changed), default))!;
        Assert.Equal("Weg 1", updated.Fields["Straße"]);
        Assert.Equal("DE001234", updated.Fields["IBAN"]);
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => service.DeleteAsync(organizationId, actorId, draftId, draft.Version, default));
        changed["mitglieds-nr"] = "43";
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(organizationId, actorId, draftId, new(updated.Version, changed), default));
        Assert.False(await service.DeleteAsync(Guid.NewGuid(), actorId, draftId, updated.Version, default));
        Assert.True(await service.DeleteAsync(organizationId, actorId, draftId, updated.Version, default));
        Assert.Empty(await db.DfbNetImportDrafts.ToListAsync());
        Assert.All(await db.AuditEntries.ToListAsync(), entry => Assert.DoesNotContain("DE001234", entry.ChangeSummary));
    }

    /// <summary>Verhindert, dass eine ältere oder abweichende Entwurfsfassung ein Mitglied anlegt und den Entwurf entfernt.</summary>
    [Fact]
    public async Task ImportDraftRequiresMatchingCurrentVersionAndSource()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid(); var draftId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.DfbNetImportDrafts.Add(new DfbNetImportDraft { DfbNetImportDraftId = draftId, OrganizationId = organizationId,
            ExternalNumber = "42", SourceData = "{\"Mitglieds-Nr\":\"42\",\"Vorname\":\"Mia\",\"Nachname\":\"Beispiel\",\"Geburtsdatum\":\"01.01.2000\",\"Straße\":\"Weg\",\"Ort\":\"Ort\",\"PLZ\":\"12345\"}", Issues = "[]" });
        await db.SaveChangesAsync();
        var drafts = new DfbNetDraftService(db);
        var initial = (await drafts.GetAsync(organizationId, draftId, default))!;
        var changed = new Dictionary<string, string>(initial.Fields) { ["Straße"] = "Neuer Weg" };
        var current = (await drafts.UpdateAsync(organizationId, actorId, draftId, new(initial.Version, changed), default))!;
        var imports = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var oldFile = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n42;Mia;Beispiel;01.01.2000;Weg;Ort;12345");
        var oldRevision = (await imports.PreviewAsync(organizationId, actorId, oldFile, default)).Revision!;
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => imports.ImportAsync(organizationId, actorId, oldFile,
            new(oldRevision, [new(2, "new", [])], new(draftId, initial.Version)), default));
        await Assert.ThrowsAsync<DfbNetImportConflictException>(() => imports.ImportAsync(organizationId, actorId, oldFile,
            new(oldRevision, [new(2, "new", [])], new(draftId, current.Version)), default));
        Assert.Empty(await db.Members.ToListAsync());
        Assert.Single(await db.DfbNetImportDrafts.ToListAsync());
        var currentFile = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ\n42;Mia;Beispiel;01.01.2000;Neuer Weg;Ort;12345");
        var revision = (await imports.PreviewAsync(organizationId, actorId, currentFile, default)).Revision!;
        var result = await imports.ImportAsync(organizationId, actorId, currentFile,
            new(revision, [new(2, "new", [])], new(draftId, current.Version)), default);
        Assert.Equal(1, result.ImportedMembers);
        Assert.Empty(await db.DfbNetImportDrafts.ToListAsync());
    }

    /// <summary>Übernimmt zukünftige Beiträge nur nach Auswahl und keine bereits beendeten Zeiträume.</summary>
    [Fact]
    public async Task ImportRequiresSelectionForFutureAndSkipsEndedContributions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Abteilungseintritt_1;Beitragsbezeichnung_1_1;Beitragsstart_1_1;Beitragsende_1_1;Beitragsbezeichnung_1_2;Beitragsstart_1_2;Beitragsbezeichnung_1_3;Beitragsstart_1_3\n" +
            "42;Mia;Beispiel;01.01.2000;Weg;Ort;12345;Fußball;01.01.2000;Alt;01.01.2020;01.01.2021;Zukunft ohne Auswahl;01.01.2099;Zukunft gewählt;01.01.2099");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        await service.ImportAsync(organizationId, actorId, file, new(revision,
            [new(2, "new", [new(0, 0, "new", false), new(0, 1, "new", false), new(0, 2, "new", true)])]), default);
        var groups = await db.ContributionGroups.OrderBy(item => item.Name).ToListAsync();
        Assert.Equal(new[] { "Alt", "Zukunft gewählt", "Zukunft ohne Auswahl" }, groups.Select(item => item.Name));
        Assert.Equal(new DateOnly(2099, 1, 1), Assert.Single(await db.ContributionGroupAssignments.ToListAsync()).ValidFrom);
    }

    /// <summary>Erhält nicht überlappende Beitragszeiträume und meldet abweichende Überlappungen statt sie zu verschlucken.</summary>
    [Fact]
    public async Task ImportDistinguishesNonOverlappingAndConflictingContributionPeriods()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid(); var actor = Guid.NewGuid(); var memberId = Guid.NewGuid(); var groupId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = org, MemberType = "Person", Status = "Active",
            FirstName = "Mia", LastName = "Test", BirthDate = new DateOnly(2000, 1, 1) });
        db.ContributionGroups.Add(new ContributionGroup { ContributionGroupId = groupId, OrganizationId = org,
            Name = "Erwachsene", AnnualAmount = 20, Currency = "EUR", EntryRule = "FullYear", IsActive = true });
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment { ContributionGroupAssignmentId = Guid.NewGuid(),
            OrganizationId = org, MemberId = memberId, ContributionGroupId = groupId, ValidFrom = new DateOnly(2099, 1, 1),
            AnnualAmountAtAssignment = 20, CurrencyAtAssignment = "EUR", EntryRuleAtAssignment = "FullYear" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var header = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Abteilungseintritt_1;Beitragsbezeichnung_1_1;Beitragsstart_1_1;Beitragsende_1_1\n";
        var file = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;Fußball;01.01.2000;Erwachsene;01.01.2020;31.12.2098");
        var preview = await service.PreviewAsync(org, actor, file, default);
        var decision = new DfbNetImportRequest(preview.Revision!, [new(2, memberId.ToString(), [new(0, 0, groupId.ToString(), false)])]);
        var imported = await service.ImportAsync(org, actor, file, decision, default);
        Assert.Contains(imported.Members[0].Imported, item => item.Contains("Beitrag Erwachsene zugeordnet"));
        Assert.Equal(2, await db.ContributionGroupAssignments.CountAsync());
        db.ChangeTracker.Clear();
        var conflictFile = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;Fußball;01.01.2000;Erwachsene;01.01.2021;31.12.2098");
        var conflictPreview = await service.PreviewAsync(org, actor, conflictFile, default);
        var result = await service.ImportAsync(org, actor, conflictFile, decision with { Revision = conflictPreview.Revision! }, default);
        Assert.Contains(result.Members[0].Issues, item => item.Contains("überlappender Zeitraum"));
        Assert.Equal(2, await db.ContributionGroupAssignments.CountAsync());
        db.ChangeTracker.Clear();
        var noStartFile = Encoding.UTF8.GetBytes(header + "42;Mia;Test;01.01.2000;Weg;Ort;12345;Fußball;;Erwachsene;;31.12.2098");
        var noStartPreview = await service.PreviewAsync(org, actor, noStartFile, default);
        var noStart = await service.ImportAsync(org, actor, noStartFile, decision with { Revision = noStartPreview.Revision! }, default);
        Assert.Contains(noStart.Members[0].Imported, item => item.Contains("Beitrag Erwachsene bereits zugeordnet"));
    }

    /// <summary>Ignoriert vorhandene oder fehlende Exportintervalle bei Vorschau und Übernahme.</summary>
    [Theory]
    [InlineData("monatlich")]
    [InlineData("unbekannt")]
    [InlineData("")]
    [InlineData(null)]
    public async Task ImportUsesAnnualIntervalRegardlessOfExport(string? sourceInterval)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1;Betrag_1_1" +
            (sourceInterval is null ? "" : ";Intervall_1_1") + "\n" +
            "42;Mia;Beispiel;01.01.2000;Weg;Ort;12345;Fußball;Erwachsene;10,00" +
            (sourceInterval is null ? "" : ";" + sourceInterval) + "\n" +
            "43;Tom;Beispiel;01.01.2001;Weg;Ort;12345;Fußball;Erwachsene;10,00" +
            (sourceInterval is null ? "" : ";halbjährlich"));
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        var row = preview.Members[0];
        var contribution = Assert.Single(Assert.Single(row.Departments).Contributions);
        Assert.Equal("jährlich", contribution.Interval);
        Assert.Equal(10m, contribution.AnnualAmountSuggestion);
        Assert.Null(contribution.IntervalIssue);
        Assert.Equal(0, row.ProblemCount);
        if (sourceInterval is not null)
            Assert.Equal(sourceInterval, row.SourceValues[preview.Columns.ToList().IndexOf("Intervall_1_1")]);
        var result = await service.ImportAsync(organizationId, actorId, file, new(preview.Revision!,
            [new(2, "new", [new(0, 0, "new", false)]), new(3, "new", [new(0, 0, "new", false)])]), default);
        Assert.All(result.Members, member => Assert.DoesNotContain(member.Issues, issue => issue.Contains("Intervall")));
        db.ChangeTracker.Clear();
        Assert.Equal("jährlich", Assert.Single(await db.ContributionGroups.ToListAsync()).SourceInterval);
        Assert.Equal(2, await db.ContributionGroupAssignments.CountAsync());
        if (sourceInterval is not null)
        {
            var source = await db.DfbNetImportSources.SingleAsync(item => item.ExternalNumber == "42");
            using var sourceData = JsonDocument.Parse(source.SourceData);
            Assert.Equal(sourceInterval, sourceData.RootElement.GetProperty("Intervall_1_1").GetString());
        }
    }

    /// <summary>Verhindert vereinsfremde Gruppenzuordnungen und verwirft die gesamte Transaktion.</summary>
    [Fact]
    public async Task ImportRejectsForeignContributionGroup()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var foreignOrganization = Guid.NewGuid(); var actorId = Guid.NewGuid(); var foreignGroup = Guid.NewGuid();
        db.Organizations.AddRange(new Organization { OrganizationId = organizationId, Name = "Verein" },
            new Organization { OrganizationId = foreignOrganization, Name = "Fremd" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        db.ContributionGroups.Add(new ContributionGroup { ContributionGroupId = foreignGroup, OrganizationId = foreignOrganization,
            Name = "Erwachsene", AnnualAmount = 100m, Currency = "EUR", EntryRule = "FullYear", IsActive = true });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1\n" +
            "42;Mia;Beispiel;01.01.2000;Weg;Ort;12345;Fußball;Erwachsene");
        var revision = (await service.PreviewAsync(organizationId, actorId, file, default)).Revision!;
        await Assert.ThrowsAsync<ArgumentException>(() => service.ImportAsync(organizationId, actorId, file, new(revision,
            [new(2, "new", [new(0, 0, foreignGroup.ToString(), false)])]), default));
        db.ChangeTracker.Clear();
        Assert.Empty(await db.Members.ToListAsync());
        Assert.Empty(await db.ContributionGroupAssignments.ToListAsync());
        Assert.Empty(await db.DfbNetImportSources.ToListAsync());
    }

    /// <summary>Erhält sämtliche Quellfelder und markiert bekannte Formatfehler feldbezogen.</summary>
    [Fact]
    public async Task PreviewPreservesEveryFieldAndReportsRecognizedErrors()
    {
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        const string csv = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;E-Mail;IBAN;Unbekannt;Beitragsstart_1_1;Betrag_1_1\n" +
                           "1;Mia;Beispiel;31.02.2000;;Ort;12345;kaputt;DE001234;\"  A; B  \";irgendwann;betrag";
        await using var input = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await new DfbNetPreviewService(db).PreviewAsync(Guid.NewGuid(), input, default);
        var row = Assert.Single(result.Members);
        Assert.Equal(12, result.Columns.Count);
        Assert.Equal(result.Columns.Count, row.SourceValues.Count);
        Assert.Equal("  A; B  ", row.SourceValues[result.Columns.ToList().IndexOf("Unbekannt")]);
        Assert.Equal("", row.SourceValues[result.Columns.ToList().IndexOf("Straße")]);
        Assert.Equal("DE001234", row.SourceValues[result.Columns.ToList().IndexOf("IBAN")]);
        Assert.Contains(row.FieldIssues, issue => issue.Column == "Geburtsdatum" && issue.Message == "Datumsformat nicht erkannt.");
        Assert.Contains(row.FieldIssues, issue => issue.Column == "Straße" && issue.Message == "Pflichtangabe fehlt.");
        Assert.Contains(row.FieldIssues, issue => issue.Column == "Beitragsstart_1_1" && issue.Message == "Datumsformat nicht erkannt.");
        Assert.Contains(row.FieldIssues, issue => issue.Column == "Betrag_1_1" && issue.Message == "Beitragsbetrag nicht erkannt.");
        Assert.Contains(row.FieldIssues, issue => issue.Column == "E-Mail" && issue.Message == "E-Mail-Format nicht erkannt.");
        Assert.DoesNotContain(row.FieldIssues, issue => issue.Column == "Unbekannt");
        Assert.Equal(5, row.ProblemCount);
    }

    /// <summary>Zählt fehlende Quellspalten und mehrdeutige Zuordnungen ohne doppelte Pflichtfeldfehler.</summary>
    [Fact]
    public async Task PreviewCountsMissingColumnsAndAmbiguousMatches()
    {
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var organizationId = Guid.NewGuid();
        db.Members.AddRange(
            new Member { MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", Status = "Active", FirstName = "Mia", LastName = "Beispiel", BirthDate = new DateOnly(2000, 1, 1) },
            new Member { MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", Status = "Active", FirstName = "Mia", LastName = "Beispiel", BirthDate = new DateOnly(2000, 1, 1) });
        await db.SaveChangesAsync();
        const string csv = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;E-Mail\n1;Mia;Beispiel;01.01.2000;kaputt";
        await using var input = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var row = Assert.Single((await new DfbNetPreviewService(db).PreviewAsync(organizationId, input, default)).Members);
        Assert.Equal(2, row.Matches.Count);
        Assert.Contains("Mehrere bestehende Mitglieder stimmen überein.", row.Errors);
        Assert.Contains(row.FieldIssues, issue => issue.Column == "Straße" && issue.Message == "Pflichtangabe fehlt.");
        Assert.Equal(5, row.ProblemCount);
    }

    /// <summary>Erkennt CSV-Zeilen und schlägt ausschließlich Daten des eigenen Vereins vor.</summary>
    [Fact]
    public async Task PreviewRecognizesQuotedFieldsAndScopedMatchesWithoutWriting()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var own = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        db.Organizations.AddRange(new Organization { OrganizationId = own, Name = "Verein" }, new Organization { OrganizationId = foreign, Name = "Fremd" });
        db.Members.AddRange(
            new Member { MemberId = Guid.NewGuid(), OrganizationId = own, MemberType = "Person", Status = "Active", FirstName = "Mia", LastName = "Beispiel", BirthDate = new DateOnly(2000, 1, 1) },
            new Member { MemberId = Guid.NewGuid(), OrganizationId = foreign, MemberType = "Person", Status = "Active", FirstName = "Mia", LastName = "Beispiel", BirthDate = new DateOnly(2000, 1, 1) });
        db.Groups.Add(new Group { GroupId = Guid.NewGuid(), OrganizationId = own, Name = "Fußball" });
        db.ContributionGroups.Add(new ContributionGroup { ContributionGroupId = Guid.NewGuid(), OrganizationId = own, Name = "Erwachsene", AnnualAmount = 120, Currency = "EUR", EntryRule = "FullYear", IsActive = true });
        await db.SaveChangesAsync();

        const string csv = "Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Abteilung_1;Beitragsbezeichnung_1_1;Betrag_1_1;Intervall_1_1;Fremder Zahler\r\n" +
                           "1;Mia;Beispiel;01.01.2000;\"Musterweg; 1\";Ort;12345;Fußball;Erwachsene;10,00;monatlich;Elternteil\r\n" +
                           "2;Tom;Test;;;;;;;;;";
        await using var input = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await new DfbNetPreviewService(db).PreviewAsync(own, input, default);
        Assert.Equal(2, result.Members.Count);
        var first = result.Members[0];
        Assert.Empty(first.Errors);
        Assert.Equal(0, first.ProblemCount);
        Assert.Single(first.Matches);
        var department = Assert.Single(first.Departments);
        Assert.Single(department.Matches);
        var contribution = Assert.Single(department.Contributions);
        Assert.Equal("10,00", contribution.Amount);
        Assert.Equal("jährlich", contribution.Interval);
        Assert.Single(contribution.Matches);
        Assert.Equal("Elternteil", first.Payer);
        Assert.Contains("Geburtsdatum fehlt oder ist ungültig.", result.Members[1].Errors);
        Assert.Contains("Straße fehlt.", result.Members[1].Errors);
        Assert.Equal(2, await db.Members.CountAsync());
        Assert.Empty(await db.AuditEntries.ToListAsync());
    }

    /// <summary>Verweigert beschädigte Kopfzeilen und Zeilen mit unpassender Spaltenzahl.</summary>
    [Theory]
    [InlineData("Mitglieds-Nr;Vorname;Vorname;Geburtsdatum\n1;A;B;01.01.2000")]
    [InlineData("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum\n1;A;B")]
    public async Task InvalidCsvIsRejected(string csv)
    {
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var input = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        await Assert.ThrowsAsync<ArgumentException>(() => new DfbNetPreviewService(db).PreviewAsync(Guid.NewGuid(), input, default));
    }

    /// <summary>Behandelt ein wahres Zahlerkennzeichen ohne abweichenden Zahler als Zahler für andere Mitglieder.</summary>
    [Fact]
    public async Task ImportTreatsFlagWithoutAlternatePayerAsPayerForOthers()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;Fremder Zahler;Abweichender Zahler Mitglied\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;true;\n2;Tom;Test;01.01.2000;Weg;Ort;12345;;Test, Mia");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        Assert.True(preview.Members[0].PaysForOthers);
        Assert.Null(preview.Members[0].Payer);
        Assert.False(preview.Members[0].PayerIsSelf);
        Assert.Empty(preview.Members[0].Errors);
        Assert.False(preview.Members[1].PaysForOthers);
        Assert.Equal("Test, Mia", preview.Members[1].Payer);
        var result = await service.ImportAsync(organizationId, actorId, file,
            new(preview.Revision!, [new(2, "new", []), new(3, "new", [], Payer: new("row:2"))]), default);
        Assert.Equal(2, result.ImportedMembers);
        Assert.Equal(0, result.ErrorCount);
        var members = await db.Members.OrderBy(item => item.MemberNumber).ToListAsync();
        var payer = Assert.Single(members, item => item.FirstName == "Mia");
        var dependent = Assert.Single(members, item => item.FirstName == "Tom");
        Assert.True(payer.PaysForOthers);
        Assert.False(dependent.PaysForOthers);
        var assignment = Assert.Single(await db.ContributionPayerAssignments.ToListAsync());
        Assert.Equal(dependent.MemberId, assignment.MemberId);
        Assert.Equal(payer.MemberId, assignment.PayerMemberId);
    }

    /// <summary>Akzeptiert das bekannte Mandatsmerkmal wiederkehrend ohne Prüfhinweis.</summary>
    [Fact]
    public async Task ImportAcceptsKnownMandateIndicatorWithoutReview()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin" });
        await db.SaveChangesAsync();
        var service = new DfbNetImportService(db, new DfbNetPreviewService(db), new EphemeralDataProtectionProvider());
        var file = Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;Straße;Ort;PLZ;IBAN;Mandatsreferenz;Mandatsmerkmal;Unterschriftsdatum\n" +
            "1;Mia;Test;01.01.2000;Weg;Ort;12345;DE89370400440532013000;REF-1;wiederkehrend;01.01.2020");
        var preview = await service.PreviewAsync(organizationId, actorId, file, default);
        var result = await service.ImportAsync(organizationId, actorId, file, new(preview.Revision!,
            [new(2, "new", [], Payment: new(true, false, true))]), default);
        var mandate = Assert.Single(await db.DirectDebitMandates.ToListAsync());
        Assert.Equal("Active", mandate.Status);
        Assert.False(mandate.RequiresReview);
        Assert.Equal("wiederkehrend", mandate.SourceIndicator);
        Assert.Equal(0, result.ErrorCount);
        Assert.Empty(Assert.Single(result.Members).Issues);
    }
}
