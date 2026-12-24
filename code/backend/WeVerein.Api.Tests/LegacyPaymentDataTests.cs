using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft den Erhalt historischer Import- und Finanzdaten sowie deren Nachbearbeitung.</summary>
public sealed class LegacyPaymentDataTests
{
    /// <summary>Migriert Nummern und Altzuordnungen, ohne widersprüchliche Freifeldwerte zu überschreiben.</summary>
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

    /// <summary>Erhält vorhandene Bankverbindungen und verknüpfte Mandate beim Upgrade.</summary>
    [Fact]
    public async Task LegacyBankMigrationPreservesExistingMandates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261206121159_MemberCsvImportIdentity");
        var org = Guid.NewGuid(); var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid(); var mandateId = Guid.NewGuid();
        var sourceId = Guid.NewGuid(); var draftId = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({org}, {"Verein"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted) VALUES ({memberId}, {org}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO MemberBankAccounts (MemberBankAccountId, OrganizationId, PayerMemberId, Iban) VALUES ({accountId}, {org}, {memberId}, {"DE89370400440532013000"})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DirectDebitMandates (DirectDebitMandateId, OrganizationId, PayerMemberId, MemberBankAccountId, MandateReference, Status, RequiresReview) VALUES ({mandateId}, {org}, {memberId}, {accountId}, {"REF"}, {"Active"}, {false})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportIdentities (OrganizationId, ExternalNumber, MemberId, SourceData) VALUES ({org}, {"123"}, {memberId}, {"{}"})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO MemberImportIdentities (OrganizationId, RowHash, MemberId) VALUES ({org}, {"hash"}, {memberId})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportSources (DfbNetImportSourceId, OrganizationId, MemberId, ExternalNumber, SourceData, ImportedAt) VALUES ({sourceId}, {org}, {memberId}, {"123"}, {"{}"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportDrafts (DfbNetImportDraftId, OrganizationId, ExternalNumber, SourceData, Issues) VALUES ({draftId}, {org}, {"456"}, {"{}"}, {"[]"})");
        await migrator.MigrateAsync();
        Assert.Equal("DE89370400440532013000", (await db.MemberBankAccounts.SingleAsync()).Iban);
        Assert.Equal(accountId, (await db.DirectDebitMandates.SingleAsync()).MemberBankAccountId);
        Assert.Equal(memberId, (await db.DfbNetImportIdentities.SingleAsync()).MemberId);
        Assert.Equal(memberId, (await db.MemberImportIdentities.SingleAsync()).MemberId);
        Assert.Equal(sourceId, (await db.DfbNetImportSources.SingleAsync()).DfbNetImportSourceId);
        Assert.Equal(draftId, (await db.DfbNetImportDrafts.SingleAsync()).DfbNetImportDraftId);
    }

    /// <summary>Migriert bestehende Mitglieder ohne Bankverbindung mit abweichender Zahlungsart in die Markierung „Keine Bankverbindung“ und entfernt die Zahlungsart.</summary>
    [Fact]
    public async Task NoBankAccountMigrationUsesLegacyPaymentMethodAndRemovesPaymentMethod()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261221175822_RemoveLegacyBankIdentifiers");
        var org = Guid.NewGuid();
        var cashSource = Guid.NewGuid(); var cashBank = Guid.NewGuid(); var lastschriftSource = Guid.NewGuid(); var incompleteBank = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Organizations (OrganizationId, Name, CreatedAt) VALUES ({org}, {"Verein"}, {0L})");
        foreach (var memberId in new[] { cashSource, cashBank, lastschriftSource, incompleteBank })
            await db.Database.ExecuteSqlAsync($"INSERT INTO Members (MemberId, OrganizationId, MemberType, Status, CustomFieldValues, GroupIds, IsDeleted) VALUES ({memberId}, {org}, {"Person"}, {"Active"}, {"{}"}, {"[]"}, {false})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportSources (DfbNetImportSourceId, OrganizationId, MemberId, ExternalNumber, SourceData, ImportedAt) VALUES ({Guid.NewGuid()}, {org}, {cashSource}, {"1"}, {"{\"Zahlungsart\":\"Bar\"}"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportSources (DfbNetImportSourceId, OrganizationId, MemberId, ExternalNumber, SourceData, ImportedAt) VALUES ({Guid.NewGuid()}, {org}, {lastschriftSource}, {"2"}, {"{\"Zahlungsart\":\"Lastschrift\"}"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO DfbNetImportSources (DfbNetImportSourceId, OrganizationId, MemberId, ExternalNumber, SourceData, ImportedAt) VALUES ({Guid.NewGuid()}, {org}, {cashBank}, {"3"}, {"{\"Zahlungsart\":\"Überweisung\"}"}, {0L})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO MemberBankAccounts (MemberBankAccountId, OrganizationId, PayerMemberId, AccountHolder, Iban, PaymentMethod) VALUES ({Guid.NewGuid()}, {org}, {cashBank}, {"Mit Bank"}, {"DE89370400440532013000"}, {"Überweisung"})");
        await db.Database.ExecuteSqlAsync($"INSERT INTO MemberBankAccounts (MemberBankAccountId, OrganizationId, PayerMemberId, AccountHolder, PaymentMethod) VALUES ({Guid.NewGuid()}, {org}, {incompleteBank}, {"Nur Halter"}, {"Überweisung"})");

        await migrator.MigrateAsync();

        Assert.True((await db.Members.SingleAsync(item => item.MemberId == cashSource)).HasNoBankAccount);
        Assert.True((await db.Members.SingleAsync(item => item.MemberId == incompleteBank)).HasNoBankAccount);
        Assert.False((await db.Members.SingleAsync(item => item.MemberId == cashBank)).HasNoBankAccount);
        Assert.False((await db.Members.SingleAsync(item => item.MemberId == lastschriftSource)).HasNoBankAccount);
        Assert.DoesNotContain(db.Model.FindEntityType(typeof(MemberBankAccount))!.GetProperties(),
            property => property.Name == "PaymentMethod");
    }

    /// <summary>Prüft die Inhaltserkennung und Größenbegrenzung von Mandatsformularen.</summary>
    [Fact]
    public void MandateDocumentValidatorChecksContentAndSize()
    {
        Assert.True(MandateDocumentValidator.TryValidate(System.Text.Encoding.ASCII.GetBytes("%PDF-1.7 Test"),
            out var pdfType, out _, out _));
        Assert.Equal("application/pdf", pdfType);
        Assert.False(MandateDocumentValidator.TryValidate(System.Text.Encoding.UTF8.GetBytes("kein Dokument"),
            out _, out var error, out _));
        Assert.Contains("PDF", error);
        Assert.False(MandateDocumentValidator.TryValidate(new byte[MandateDocumentValidator.MaximumSizeBytes + 1],
            out _, out _, out var tooLarge));
        Assert.True(tooLarge);
    }

    /// <summary>Speichert ein Mandatsformular, ersetzt es und liefert es nur für berechtigte Mitglieder zurück.</summary>
    [Fact]
    public async Task MandateDocumentCanBeStoredReplacedAndRead()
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
            PayerMemberId = member, Iban = "DE89370400440532013000" });
        db.DirectDebitMandates.Add(new DirectDebitMandate { DirectDebitMandateId = mandateId, OrganizationId = org,
            PayerMemberId = member, MemberBankAccountId = accountId, MandateReference = "REF-DOC", Status = "Active" });
        await db.SaveChangesAsync();
        var service = new DfbNetPaymentDetailsService(db);
        var first = System.Text.Encoding.ASCII.GetBytes("%PDF-1.7 Mandat");
        Assert.True(await service.SaveMandateDocumentAsync(org, actor, member, mandateId, "mandat.pdf", "application/pdf", first, default));
        var details = (await service.GetAsync(org, member, default))!;
        Assert.Equal("mandat.pdf", Assert.Single(details.Mandates).Document!.FileName);
        var loaded = (await service.GetMandateDocumentAsync(org, member, mandateId, default))!;
        Assert.Equal(first, loaded.Data);
        Assert.Null(await service.GetMandateDocumentAsync(Guid.NewGuid(), member, mandateId, default));
        Assert.False(await service.SaveMandateDocumentAsync(org, actor, member, mandateId, "leer.pdf", "application/pdf", [], default));
        var second = System.Text.Encoding.ASCII.GetBytes("%PDF-1.7 Ersetzt");
        Assert.True(await service.SaveMandateDocumentAsync(org, actor, member, mandateId, "mandat-neu.pdf", "application/pdf", second, default));
        var replaced = (await service.GetMandateDocumentAsync(org, member, mandateId, default))!;
        Assert.Equal("mandat-neu.pdf", replaced.FileName);
        Assert.Equal(second, replaced.Data);
        Assert.Contains(db.AuditEntries, entry => entry.Action == "MandateDocumentUploaded");
    }

    /// <summary>Schützt Finanzkorrekturen durch Bestätigung, Organisationsgrenzen, Versionsprüfung und Referenzschutz.</summary>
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
        await Assert.ThrowsAsync<ArgumentException>(() => service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(Assert.Single(afterAccountChange.Accounts).Version, "", null, true)
            {
                Changes = new Dictionary<string, string?> { ["iban"] = "DE00512108001245126199", ["bankName"] = "Ungültig" }
            }, default));
        db.ChangeTracker.Clear();
        Assert.True(await service.CorrectAsync(org, actor, member, "accounts", accountId,
            new(Assert.Single(afterAccountChange.Accounts).Version, "", null, true)
            {
                Changes = new Dictionary<string, string?> { ["iban"] = "DE89 3704 0044 0532 0130 00", ["bankName"] = "Direkt" }
            }, default));
        db.ChangeTracker.Clear();
        var directChanged = (await service.GetAsync(org, member, default))!;
        Assert.Equal("DE89370400440532013000", Assert.Single(directChanged.Accounts).Iban);
        Assert.Equal("Direkt", Assert.Single(directChanged.Accounts).BankName);
        mandateVersion = Assert.Single(directChanged.Mandates).Version;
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
}
