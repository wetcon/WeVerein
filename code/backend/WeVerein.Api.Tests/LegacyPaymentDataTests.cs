using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft den Erhalt historischer Import- und Finanzdaten sowie deren Nachbearbeitung.</summary>
public sealed class LegacyPaymentDataTests
{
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
