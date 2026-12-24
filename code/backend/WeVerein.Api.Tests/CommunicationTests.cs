using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Vorlagen, Serienversand, Automatisierungen, SMTP-Verschlüsselung und Protokollierung.</summary>
public sealed class CommunicationTests
{
    /// <summary>Validiert Platzhalter, erzeugt eine Vorschau und schützt referenzierte Vorlagen vor Löschen und Deaktivieren.</summary>
    [Fact]
    public async Task TemplateValidationPreviewAndReferenceProtection()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
        await db.SaveChangesAsync();
        var service = new EmailTemplateService(db);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(organizationId, actorId,
            new EmailTemplateRequest { Name = "Ungültig", Subject = "Hi", Body = "{{Unbekannt}}" }, default));
        var template = await service.CreateAsync(organizationId, actorId,
            new EmailTemplateRequest { Name = "Geburtstag", Subject = "Hallo {{Vorname}}", Body = "{{Name}} aus {{Organisation}}: {{Anlass}}" }, default);
        var preview = await service.PreviewAsync(organizationId, new EmailTemplatePreviewRequest
        {
            Subject = template.Subject, Body = template.Body
        }, default);
        Assert.Equal("Hallo Max", preview.Subject);
        Assert.Contains("Max Mustermann aus Testverein: Geburtstag", preview.Body);
        var campaign = new EmailCampaign
        {
            EmailCampaignId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Kampagne", EmailTemplateId = template.EmailTemplateId,
            Subject = template.Subject, Body = template.Body, Status = "Draft", CreatedBy = actorId
        };
        db.EmailCampaigns.Add(campaign);
        await db.SaveChangesAsync();
        Assert.True(await service.DeleteAsync(organizationId, actorId, template.EmailTemplateId, default));
        Assert.False(await service.DeleteAsync(organizationId, actorId, template.EmailTemplateId, default));
        Assert.Null((await db.EmailCampaigns.AsNoTracking().SingleAsync(item => item.EmailCampaignId == campaign.EmailCampaignId)).EmailTemplateId);
        var secondTemplate = await service.CreateAsync(organizationId, actorId,
            new EmailTemplateRequest { Name = "Geburtstag 2", Subject = "Hallo {{Vorname}}", Body = "{{Name}}" }, default);
        db.AutomatedEmailRules.Add(new AutomatedEmailRule
        {
            AutomatedEmailRuleId = Guid.NewGuid(), OrganizationId = organizationId, TriggerType = "Birthday",
            TemplateId = secondTemplate.EmailTemplateId, IsActive = true, SendOffsetDays = 0
        });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteAsync(organizationId, actorId, secondTemplate.EmailTemplateId, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(organizationId, actorId, secondTemplate.EmailTemplateId,
            new EmailTemplateRequest { IsActive = false }, default));
    }

    /// <summary>Löscht eine Kampagne samt Protokolleintrag und meldet unbekannte Kennungen als nicht gefunden.</summary>
    [Fact]
    public async Task CampaignCanBeDeletedAndAuditsDeletion()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
        await db.SaveChangesAsync();
        var service = new EmailCampaignService(db,
            new SmtpSettingsService(db, new ConfigurationBuilder().Build(), new TestProtector()), new TestEmailSender());
        var campaign = await service.CreateAsync(organizationId, actorId,
            new EmailCampaignRequest { Name = "Löschbar", Subject = "Hallo", Body = "Text" }, default);
        Assert.True(await service.DeleteAsync(organizationId, actorId, campaign.EmailCampaignId, default));
        Assert.False(await service.DeleteAsync(organizationId, actorId, campaign.EmailCampaignId, default));
        Assert.DoesNotContain(await service.ListAsync(organizationId, default), item => item.EmailCampaignId == campaign.EmailCampaignId);
        var audit = await db.AuditEntries.SingleAsync(item =>
            item.EntityType == "EmailCampaign" && item.EntityId == campaign.EmailCampaignId && item.Action == "EmailCampaignDeleted");
        Assert.Equal(actorId, audit.AdministratorId);
    }

    /// <summary>Dedupliziert Empfänger, prüft Bestätigung und protokolliert Fehler; erneuter Versand trifft nur fehlgeschlagene Empfänger.</summary>
    [Fact]
    public async Task CampaignSendLogsEveryAttemptAndResendsOnlyFailedRecipients()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
        var ada = new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", FirstName = "Ada", LastName = "Lovelace",
            BirthDate = new DateOnly(1990, 1, 1), EntryDate = new DateOnly(2020, 1, 1), Status = "Active",
            PrimaryEmail = "ada@example.invalid", EmailConsentStatus = "Granted", Address = new MemberAddress { Street = "Weg 1", City = "Ort", PostalCode = "12345" }
        };
        var revoked = new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", FirstName = "Rev", LastName = "Revoked",
            BirthDate = new DateOnly(1990, 1, 1), EntryDate = new DateOnly(2020, 1, 1), Status = "Active",
            PrimaryEmail = "revoked@example.invalid", EmailConsentStatus = "Revoked", Address = new MemberAddress { Street = "Weg 2", City = "Ort", PostalCode = "12345" }
        };
        db.Members.AddRange(ada, revoked);
        db.Contacts.Add(new Contact
        {
            ContactId = Guid.NewGuid(), OrganizationId = organizationId, ContactType = "Person",
            FirstName = "Ada", LastName = "Kontakt", Email = "ADA@example.invalid", EmailConsentStatus = "Unknown"
        });
        db.OrganizationSmtpSettings.Add(new OrganizationSmtpSettings
        {
            OrganizationId = organizationId, Host = "smtp.test", Port = 587, From = "verein@example.invalid",
            PublicBaseUrl = "https://example.invalid", UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actorId
        });
        await db.SaveChangesAsync();
        var smtp = new SmtpSettingsService(db, new ConfigurationBuilder().Build(), new TestProtector());
        var sender = new TestEmailSender { FailRecipient = "ada@example.invalid" };
        var service = new EmailCampaignService(db, smtp, sender);
        var campaign = await service.CreateAsync(organizationId, actorId, new EmailCampaignRequest
        {
            Name = "Rundschreiben", Subject = "Hallo {{Vorname}}", Body = "Text für {{Name}}",
            RecipientFilter = new EmailRecipientFilter { MemberStatus = "Active", ContactType = "Person" }
        }, default);
        var preview = await service.PreviewAsync(organizationId, campaign.EmailCampaignId, default);
        Assert.Equal(1, preview.RecipientCount);
        Assert.Equal(2, preview.SkippedCount);
        Assert.Contains(preview.Skipped, item => item.Reason.Contains("widerrufen"));
        Assert.Contains(preview.Skipped, item => item.Reason.Contains("Doppelte"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SendAsync(organizationId, actorId, campaign.EmailCampaignId, false, default));
        var sent = await service.SendAsync(organizationId, actorId, campaign.EmailCampaignId, true, default);
        Assert.Equal("Failed", sent.Status);
        var logs = await db.EmailLogs.AsNoTracking().Where(item => item.RelatedEntityId == campaign.EmailCampaignId).ToListAsync();
        var log = Assert.Single(logs);
        Assert.Equal("Failed", log.Status);
        Assert.False(string.IsNullOrWhiteSpace(log.ErrorMessage));
        sender.FailRecipient = null;
        var resent = await service.SendAsync(organizationId, actorId, campaign.EmailCampaignId, true, default);
        Assert.Equal("Sent", resent.Status);
        logs = await db.EmailLogs.AsNoTracking().Where(item => item.RelatedEntityId == campaign.EmailCampaignId).ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, item => Assert.Equal("ada@example.invalid", item.Recipient));
        Assert.Equal("communications", logs[0].Module);
        Assert.Contains(actorId, (await db.AuditEntries.Select(item => item.AdministratorId).ToListAsync()));
    }

    /// <summary>Erzeugt automatisierte Aufträge nur für einwilligende aktive Mitglieder und verarbeitet sie idempotent.</summary>
    [Fact]
    public async Task AutomatedMessagesRespectConsentOffsetAndUniqueness()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var localToday = new DateOnly(2026, 5, 10);
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
        var eligible = new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", FirstName = "Ada", LastName = "Lovelace",
            BirthDate = new DateOnly(1990, 5, 12), EntryDate = new DateOnly(2020, 1, 1), Status = "Active",
            PrimaryEmail = "ada@example.invalid", EmailConsentStatus = "Granted", AutomatedEmailsEnabled = true,
            Address = new MemberAddress { Street = "Weg 1", City = "Ort", PostalCode = "12345" }
        };
        var noAutomation = new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", FirstName = "No", LastName = "Automation",
            BirthDate = new DateOnly(1990, 5, 12), EntryDate = new DateOnly(2020, 1, 1), Status = "Active",
            PrimaryEmail = "no@example.invalid", EmailConsentStatus = "Granted", AutomatedEmailsEnabled = false,
            Address = new MemberAddress { Street = "Weg 2", City = "Ort", PostalCode = "12345" }
        };
        db.Members.AddRange(eligible, noAutomation);
        db.OrganizationSmtpSettings.Add(new OrganizationSmtpSettings
        {
            OrganizationId = organizationId, Host = "smtp.test", Port = 587, From = "verein@example.invalid",
            PublicBaseUrl = "https://example.invalid", UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actorId
        });
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var template = await templateService.CreateAsync(organizationId, actorId,
            new EmailTemplateRequest { Name = "Geburtstag", Subject = "Alles Gute", Body = "Hallo {{Vorname}} zu {{Anlass}} am {{Anlassdatum}}" }, default);
        var sender = new TestEmailSender();
        var service = new AutomatedEmailService(db,
            new SmtpSettingsService(db, new ConfigurationBuilder().Build(), new TestProtector()), sender);
        var rule = await service.CreateAsync(organizationId, actorId, new AutomatedEmailRuleRequest
        {
            TriggerType = "Birthday", TemplateId = template.EmailTemplateId, IsActive = true, SendOffsetDays = 2
        }, default);
        await service.ProcessDueAsync(organizationId, localToday, default);
        var dispatch = Assert.Single(await db.AutomatedEmailDispatches.AsNoTracking().ToListAsync());
        Assert.Equal(eligible.MemberId, dispatch.MemberId);
        Assert.Equal("Sent", dispatch.Status);
        Assert.Equal("Alles Gute", Assert.Single(sender.Messages).Subject);
        var log = Assert.Single(await db.EmailLogs.AsNoTracking().ToListAsync());
        Assert.Equal("communications", log.Module);
        Assert.Equal("AutomatedEmailRule", log.RelatedEntityType);
        await service.ProcessDueAsync(organizationId, localToday, default);
        Assert.Single(await db.AutomatedEmailDispatches.AsNoTracking().ToListAsync());
        var duplicate = await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(organizationId, actorId,
            new AutomatedEmailRuleRequest { TriggerType = "Birthday", TemplateId = template.EmailTemplateId, IsActive = true }, default));
        Assert.Contains("aktive Regel", duplicate.Message);
        Assert.True(rule.IsActive);
    }

    /// <summary>Verschlüsselt das SMTP-Passwort, gibt es nie zurück und behält es bei leerer Änderung bei.</summary>
    [Fact]
    public async Task SmtpSettingsEncryptAndPreservePassword()
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new WeVereinDbContext(options);
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
        await db.SaveChangesAsync();
        var protector = new TestProtector();
        var service = new SmtpSettingsService(db, new ConfigurationBuilder().Build(), protector);
        var request = new SmtpSettingsUpdateRequest
        {
            Host = "smtp.example.org", Port = 587, From = "verein@example.org", PublicBaseUrl = "https://example.org/",
            Username = "user", Password = "Secret123!"
        };
        var saved = await service.UpdateAsync(organizationId, actorId, request, default);
        Assert.True(saved.HasPassword);
        Assert.DoesNotContain("Secret123!", saved.ToString());
        var stored = await db.OrganizationSmtpSettings.SingleAsync();
        Assert.NotEqual("Secret123!", stored.EncryptedPassword);
        Assert.StartsWith("enc:", stored.EncryptedPassword);
        Assert.Equal("Secret123!", (await service.GetEffectiveAsync(organizationId, default)).Password);
        await service.UpdateAsync(organizationId, actorId, new SmtpSettingsUpdateRequest
        {
            Host = "smtp2.example.org", Port = 2525, From = "verein@example.org", PublicBaseUrl = "https://example.org", Username = "user"
        }, default);
        Assert.Equal("Secret123!", (await service.GetEffectiveAsync(organizationId, default)).Password);
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(organizationId, actorId, new SmtpSettingsUpdateRequest
        {
            Host = "smtp.example.org", Port = 587, From = "verein@example.org", PublicBaseUrl = "https://example.org",
            Username = "user", ClearPassword = true
        }, default));
        var audits = await db.AuditEntries.AsNoTracking().ToListAsync();
        Assert.NotEmpty(audits);
        Assert.All(audits, audit => Assert.DoesNotContain("Secret123!", audit.ChangeSummary));
    }

    /// <summary>Überschreibt ein nicht mehr entschlüsselbares SMTP-Passwort beim erneuten Speichern.</summary>
    [Fact]
    public async Task SmtpSettingsUpdateReplacesUndecryptablePassword()
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new WeVereinDbContext(options);
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
        db.OrganizationSmtpSettings.Add(new OrganizationSmtpSettings
        {
            OrganizationId = organizationId, Host = "smtp.example.org", Port = 587, From = "verein@example.org",
            PublicBaseUrl = "https://example.org", Username = "user", EncryptedPassword = "stale",
            UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actorId
        });
        await db.SaveChangesAsync();
        var service = new SmtpSettingsService(db, new ConfigurationBuilder().Build(), new TestProtector());
        await Assert.ThrowsAsync<SmtpConfigurationException>(() => service.GetAsync(organizationId, default));
        var saved = await service.UpdateAsync(organizationId, actorId, new SmtpSettingsUpdateRequest
        {
            Host = "smtp.example.org", Port = 587, From = "verein@example.org", PublicBaseUrl = "https://example.org",
            Username = "user", Password = "NewSecret123!"
        }, default);
        Assert.True(saved.HasPassword);
        Assert.Equal("NewSecret123!", (await service.GetEffectiveAsync(organizationId, default)).Password);
    }

    /// <summary>Berücksichtigt alle Mitglieder und Kontakte mit E-Mail-Adresse und filtert sie über die Personensuche.</summary>
    [Fact]
    public async Task CampaignRecipientsIncludeAllPersonsWithEmailAndSupportSearch()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
        db.OrganizationSmtpSettings.Add(new OrganizationSmtpSettings
        {
            OrganizationId = organizationId, Host = "smtp.test", Port = 587, From = "verein@example.invalid",
            PublicBaseUrl = "https://example.invalid", UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actorId
        });
        db.Members.AddRange(
            new Member
            {
                MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", FirstName = "Ada", LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1), EntryDate = new DateOnly(2020, 1, 1), Status = "Active",
                PrimaryEmail = "ada@example.invalid", Address = new MemberAddress { Street = "Weg 1", City = "Ort", PostalCode = "12345" }
            },
            new Member
            {
                MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", FirstName = "Former", LastName = "Person",
                BirthDate = new DateOnly(1980, 1, 1), EntryDate = new DateOnly(2000, 1, 1), ExitDate = new DateOnly(2020, 12, 31), Status = "Former",
                PrimaryEmail = "former@example.invalid", Address = new MemberAddress { Street = "Weg 2", City = "Ort", PostalCode = "12345" }
            },
            new Member
            {
                MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", FirstName = "Ohne", LastName = "Adresse",
                BirthDate = new DateOnly(1990, 1, 1), EntryDate = new DateOnly(2020, 1, 1), Status = "Active",
                Address = new MemberAddress { Street = "Weg 3", City = "Ort", PostalCode = "12345" }
            });
        db.Contacts.AddRange(
            new Contact
            {
                ContactId = Guid.NewGuid(), OrganizationId = organizationId, ContactType = "Person",
                FirstName = "Contact", LastName = "Person", Email = "contact@example.invalid"
            },
            new Contact
            {
                ContactId = Guid.NewGuid(), OrganizationId = organizationId, ContactType = "Person",
                FirstName = "Ada", LastName = "Contact", Email = "ada.contact@example.invalid"
            });
        await db.SaveChangesAsync();
        var service = new EmailCampaignService(db,
            new SmtpSettingsService(db, new ConfigurationBuilder().Build(), new TestProtector()), new TestEmailSender());
        var campaign = await service.CreateAsync(organizationId, actorId,
            new EmailCampaignRequest { Name = "Alle Personen", Subject = "Hallo", Body = "Text", RecipientFilter = new EmailRecipientFilter() }, default);
        var all = await service.PreviewAsync(organizationId, campaign.EmailCampaignId, default);
        Assert.Equal(4, all.RecipientCount);
        Assert.Equal(1, all.SkippedCount);
        Assert.Contains(all.Skipped, item => item.Reason.Contains("E-Mail-Adresse fehlt"));
        Assert.Contains(all.Recipients, item => item.Email == "former@example.invalid");
        Assert.Contains(all.Recipients, item => item.Email == "contact@example.invalid");
        var searched = await service.CreateAsync(organizationId, actorId,
            new EmailCampaignRequest
            {
                Name = "Suche Ada", Subject = "Hallo", Body = "Text",
                RecipientFilter = new EmailRecipientFilter { Search = "ada" }
            }, default);
        var result = await service.PreviewAsync(organizationId, searched.EmailCampaignId, default);
        Assert.Equal(2, result.RecipientCount);
        Assert.All(result.Recipients, item => Assert.Contains("ada", item.Email));
        var byAddress = await service.CreateAsync(organizationId, actorId,
            new EmailCampaignRequest
            {
                Name = "Suche Adresse", Subject = "Hallo", Body = "Text",
                RecipientFilter = new EmailRecipientFilter { Search = "former@" }
            }, default);
        Assert.Equal("former@example.invalid", Assert.Single((await service.PreviewAsync(organizationId, byAddress.EmailCampaignId, default)).Recipients).Email);
    }

    /// <summary>Speichert den E-Mail-Einwilligungsstatus eines Kontakts und gibt ihn in der Antwort zurück.</summary>
    [Fact]
    public async Task ContactConsentStatusIsStoredAndUpdated()
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new WeVereinDbContext(options);
        var organizationId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        await db.SaveChangesAsync();
        var service = new ContactService(db);
        var created = await service.CreateAsync(organizationId, Guid.NewGuid(), new ContactRequest
        {
            ContactType = "Person", FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.invalid", EmailConsentStatus = "Granted"
        }, default);
        Assert.Equal("Granted", created.EmailConsentStatus);
        var updated = await service.UpdateAsync(organizationId, Guid.NewGuid(), created.ContactId,
            new PartialContactRequest { EmailConsentStatus = "Revoked" }, default);
        Assert.Equal("Revoked", updated!.EmailConsentStatus);
    }

    private static WeVereinDbContext CreateSqlite(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);

    private sealed class TestProtector : ISmtpSettingsProtector
    {
        public string Protect(string password) => "enc:" + password;
        public string Unprotect(string encryptedPassword) => encryptedPassword.StartsWith("enc:") ? encryptedPassword[4..] : throw new SmtpConfigurationException("Ungültig");
    }

    private sealed class TestEmailSender : IEmailSender
    {
        public string? FailRecipient { get; set; }
        public List<UiTestEmailMessage> Messages { get; } = [];

        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken)
        {
            if (string.Equals(FailRecipient, recipientEmail, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Zustellung fehlgeschlagen");
            Messages.Add(new UiTestEmailMessage(organizationId, recipientEmail, subject, body));
            return Task.CompletedTask;
        }
    }
}
