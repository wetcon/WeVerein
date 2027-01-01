using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Vorlagenzuordnungen, Vorschau, Freigabeschutz und den Versand von Systembenachrichtigungen.</summary>
public sealed class NotificationEmailTests
{
    /// <summary>Prüft Katalog, Platzhalterregeln, Eindeutigkeit, Referenzschutz und Protokollierung von Zuordnungen.</summary>
    [Fact]
    public async Task CatalogAssignmentValidationAndReferenceProtectionWork()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid(); var otherActorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein", actorId);
        SeedOrganization(db, otherOrganizationId, "Anderer Verein", otherActorId);
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var service = new NotificationEmailService(db);

        var catalog = await service.ListAsync(organizationId, default);
        Assert.Equal(14, catalog.Count);
        var resetEntry = catalog.Single(item => item.NotificationType == "AdministrationPasswordReset");
        Assert.Equal("administration", resetEntry.Module);
        Assert.Contains("Link", resetEntry.AllowedPlaceholders);
        Assert.Equal(["Link"], resetEntry.RequiredPlaceholders);
        Assert.Null(resetEntry.EmailTemplateId);
        var invitationEntry = catalog.Single(item => item.NotificationType == "AdministrationInvitation");
        Assert.Equal("administration", invitationEntry.Module);
        Assert.Contains("Link", invitationEntry.AllowedPlaceholders);
        Assert.Equal(["Link"], invitationEntry.RequiredPlaceholders);

        var template = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Zurücksetzen", Subject = "Hallo {{Vorname}}", Body = "Link: {{Link}} für {{Organisation}}"
        }, default);
        var assigned = await service.AssignAsync(organizationId, actorId, "AdministrationPasswordReset",
            new NotificationEmailTemplateRequest { EmailTemplateId = template.EmailTemplateId }, default);
        Assert.Equal(template.EmailTemplateId, assigned.EmailTemplateId);
        Assert.Equal("Zurücksetzen", assigned.EmailTemplateName);

        var replacement = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Zurücksetzen neu", Subject = "Neu", Body = "{{Link}}"
        }, default);
        await service.AssignAsync(organizationId, actorId, "AdministrationPasswordReset",
            new NotificationEmailTemplateRequest { EmailTemplateId = replacement.EmailTemplateId }, default);
        Assert.Equal(1, await db.NotificationEmailTemplates.CountAsync(item =>
            item.OrganizationId == organizationId && item.NotificationType == "AdministrationPasswordReset"));

        await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(organizationId, actorId,
            "Unbekannt", new NotificationEmailTemplateRequest { EmailTemplateId = template.EmailTemplateId }, default));
        var automatedTemplate = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Anlass", Subject = "Hallo", Body = "{{Anlass}} {{Link}}"
        }, default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(organizationId, actorId,
            "AdministrationPasswordReset", new NotificationEmailTemplateRequest { EmailTemplateId = automatedTemplate.EmailTemplateId }, default));
        var missingRequired = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Ohne Link", Subject = "Hallo", Body = "{{Vorname}}"
        }, default);
        var missingError = await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(organizationId, actorId,
            "AdministrationPasswordReset", new NotificationEmailTemplateRequest { EmailTemplateId = missingRequired.EmailTemplateId }, default));
        Assert.Contains("{{Link}}", missingError.Message);
        var inactive = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Inaktiv", Subject = "Hallo", Body = "{{Link}}", IsActive = false
        }, default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(organizationId, actorId,
            "AdministrationPasswordReset", new NotificationEmailTemplateRequest { EmailTemplateId = inactive.EmailTemplateId }, default));
        var otherTemplate = await templateService.CreateAsync(otherOrganizationId, otherActorId, new EmailTemplateRequest
        {
            Name = "Fremd", Subject = "Hallo", Body = "{{Link}}"
        }, default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.AssignAsync(organizationId, actorId,
            "AdministrationPasswordReset", new NotificationEmailTemplateRequest { EmailTemplateId = otherTemplate.EmailTemplateId }, default));
        var stillAssigned = await db.NotificationEmailTemplates.AsNoTracking().SingleAsync(item =>
            item.OrganizationId == organizationId && item.NotificationType == "AdministrationPasswordReset");
        Assert.Equal(replacement.EmailTemplateId, stillAssigned.EmailTemplateId);

        await Assert.ThrowsAsync<ArgumentException>(() => templateService.UpdateAsync(organizationId, actorId,
            replacement.EmailTemplateId, new EmailTemplateRequest { Body = "Ohne Platzhalter" }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => templateService.UpdateAsync(organizationId, actorId,
            replacement.EmailTemplateId, new EmailTemplateRequest { IsActive = false }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => templateService.DeleteAsync(organizationId, actorId,
            replacement.EmailTemplateId, default));
        var unchanged = await db.EmailTemplates.AsNoTracking().SingleAsync(item => item.EmailTemplateId == replacement.EmailTemplateId);
        Assert.Equal("{{Link}}", unchanged.Body);
        Assert.True(unchanged.IsActive);

        var removed = await service.AssignAsync(organizationId, actorId, "AdministrationPasswordReset",
            new NotificationEmailTemplateRequest { EmailTemplateId = null }, default);
        Assert.Null(removed.EmailTemplateId);
        Assert.Equal(0, await db.NotificationEmailTemplates.CountAsync(item => item.OrganizationId == organizationId));
        Assert.True(await templateService.DeleteAsync(organizationId, actorId, replacement.EmailTemplateId, default));

        var audits = await db.AuditEntries.AsNoTracking().Where(item => item.EntityType == "NotificationEmailTemplate")
            .OrderBy(item => item.OccurredAt).ToListAsync();
        Assert.Contains(audits, item => item.Action == "NotificationEmailTemplateAssigned" &&
            item.ChangeSummary!.Contains("Zurücksetzen neu"));
        Assert.Contains(audits, item => item.Action == "NotificationEmailTemplateRemoved" &&
            item.ChangeSummary!.Contains("Zurücksetzen neu"));
        Assert.All(audits, item => Assert.DoesNotContain("Link:", item.ChangeSummary));
    }

    /// <summary>Prüft Vorschau mit festen Beispieldaten ohne Versand, Protokoll oder reale Mitgliedsdaten.</summary>
    [Fact]
    public async Task PreviewUsesFixedExamplesWithoutLoggingOrRealData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein", actorId);
        db.Members.Add(new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person",
            FirstName = "Geheim", LastName = "Person", PrimaryEmail = "geheim@example.invalid", Status = "Active"
        });
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var service = new NotificationEmailService(db);
        var template = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Reset", Subject = "Hallo {{Vorname}}", Body = "Link: {{Link}} von {{Organisation}}"
        }, default);
        await service.AssignAsync(organizationId, actorId, "AdministrationPasswordReset",
            new NotificationEmailTemplateRequest { EmailTemplateId = template.EmailTemplateId }, default);

        var preview = await service.PreviewAsync(organizationId, "AdministrationPasswordReset", default);
        Assert.True(preview.UsesTemplate);
        Assert.Equal("Hallo Max", preview.Subject);
        Assert.Contains("https://example.invalid/beispiel", preview.Body);
        Assert.Contains("Testverein", preview.Body);
        Assert.DoesNotContain("Geheim", preview.Subject + preview.Body);

        var standard = await service.PreviewAsync(organizationId, "MemberInvitation", default);
        Assert.False(standard.UsesTemplate);
        Assert.Contains("https://example.invalid/beispiel", standard.Body);
        Assert.DoesNotContain("Geheim", standard.Subject + standard.Body);
        Assert.Empty(await db.EmailLogs.ToListAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => service.PreviewAsync(organizationId, "Unbekannt", default));

        var templatePreview = await templateService.PreviewAsync(organizationId, new EmailTemplatePreviewRequest
        {
            Subject = "Kurs: {{Kurs}}", Body = "Gebühr: {{Kursgebühr}}"
        }, default);
        Assert.Equal("Kurs: Beispielkurs", templatePreview.Subject);
        Assert.Equal("Gebühr: 50,00 €", templatePreview.Body);
    }

    /// <summary>Lehnt Vorlagen mit unpassenden Platzhaltern für Kampagnen und Automatisierungen ab.</summary>
    [Fact]
    public async Task CampaignAndAutomationRejectIncompatibleTemplatePlaceholders()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein", actorId);
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var notificationTemplate = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Mit Link", Subject = "Hallo", Body = "{{Link}}"
        }, default);
        var campaignService = new EmailCampaignService(db,
            new SmtpSettingsService(db, new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new TestProtector()),
            new TestEmailSender());
        var automationService = new AutomatedEmailService(db,
            new SmtpSettingsService(db, new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new TestProtector()),
            new TestEmailSender());
        await Assert.ThrowsAsync<ArgumentException>(() => campaignService.CreateAsync(organizationId, actorId,
            new EmailCampaignRequest { Name = "Kampagne", EmailTemplateId = notificationTemplate.EmailTemplateId }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => automationService.CreateAsync(organizationId, actorId,
            new AutomatedEmailRuleRequest { TriggerType = "Birthday", TemplateId = notificationTemplate.EmailTemplateId, IsActive = false }, default));
        var automatedTemplate = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Mit Anlass", Subject = "Hallo {{Vorname}}", Body = "{{Anlass}}"
        }, default);
        await Assert.ThrowsAsync<ArgumentException>(() => campaignService.CreateAsync(organizationId, actorId,
            new EmailCampaignRequest { Name = "Kampagne 2", EmailTemplateId = automatedTemplate.EmailTemplateId }, default));
        var rule = await automationService.CreateAsync(organizationId, actorId,
            new AutomatedEmailRuleRequest { TriggerType = "Birthday", TemplateId = automatedTemplate.EmailTemplateId, IsActive = false }, default);
        Assert.Equal(automatedTemplate.EmailTemplateId, rule.TemplateId);
    }

    /// <summary>Rendert zugeordnete Vorlagen, ersetzt fehlende Werte leer und fällt auf den Standardtext zurück.</summary>
    [Fact]
    public async Task ResolutionRendersTemplateReplacesMissingValuesAndFallsBack()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein", actorId);
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var service = new NotificationEmailService(db);
        var template = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Reset", Subject = "Hallo {{Vorname}}", Body = "Link: {{Link}} / {{Nachname}} / {{Firma}}"
        }, default);
        await service.AssignAsync(organizationId, actorId, "AdministrationPasswordReset",
            new NotificationEmailTemplateRequest { EmailTemplateId = template.EmailTemplateId }, default);
        var values = NotificationPlaceholderValues.Create("Testverein", "ada@example.invalid");
        values["Vorname"] = "Ada"; values["Link"] = "https://example.invalid/reset";
        var resolved = await service.ResolveAsync(organizationId, "AdministrationPasswordReset", values,
            "Standard", "Standardtext", default);
        Assert.Equal("Hallo Ada", resolved.Subject);
        Assert.Equal("Link: https://example.invalid/reset /  / ", resolved.Body);

        var storedTemplate = await db.EmailTemplates.SingleAsync(item => item.EmailTemplateId == template.EmailTemplateId);
        storedTemplate.IsActive = false;
        await db.SaveChangesAsync();
        var fallback = await service.ResolveAsync(organizationId, "AdministrationPasswordReset", values,
            "Standard", "Standardtext", default);
        Assert.Equal("Standard", fallback.Subject);
        Assert.Equal("Standardtext", fallback.Body);

        storedTemplate.IsActive = true;
        db.NotificationEmailTemplates.RemoveRange(await db.NotificationEmailTemplates.ToListAsync());
        await db.SaveChangesAsync();
        var missingAssignment = await service.ResolveAsync(organizationId, "AdministrationPasswordReset", values,
            "Standard", "Standardtext", default);
        Assert.Equal("Standard", missingAssignment.Subject);
        Assert.Equal("Standardtext", missingAssignment.Body);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ResolveAsync(organizationId, "Unbekannt",
            values, "Standard", "Standardtext", default));
    }

    /// <summary>Versendet Termineinladungen mit zugeordneter Vorlage samt Anhang und gerendertem Protokoll.</summary>
    [Fact]
    public async Task EventInvitationUsesAssignedTemplateForContentLogAndAttachment()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid(); var eventId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein", actorId);
        var memberId = Guid.NewGuid();
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", FirstName = "Ada",
            LastName = "Lovelace", MemberNumber = 4711, PrimaryEmail = "ada@example.invalid",
            Status = "Active", EmailConsentStatus = "Unknown"
        });
        db.Events.Add(new Event
        {
            EventId = eventId, OrganizationId = organizationId, Title = "Jahresempfang",
            StartsAt = new DateTimeOffset(2027, 6, 1, 18, 0, 0, TimeSpan.Zero),
            EndsAt = new DateTimeOffset(2027, 6, 1, 20, 0, 0, TimeSpan.Zero),
            LocationText = "Vereinsheim", Visibility = "Internal"
        });
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var template = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Einladung", Subject = "Einladung für {{Vorname}}: {{Termin}}",
            Body = "{{Termin}} am {{Beginn}} in {{Ort}} für {{Name}}. Link: {{Link}}. Nummer: {{Mitgliedsnummer}}"
        }, default);
        var notificationService = new NotificationEmailService(db);
        await notificationService.AssignAsync(organizationId, actorId, "EventInvitation",
            new NotificationEmailTemplateRequest { EmailTemplateId = template.EmailTemplateId }, default);
        var sender = new TestEmailSender();
        var service = new EventInvitationService(db, new TestSmtpSettings(), sender, notificationService);
        var result = await service.SendAsync(organizationId, actorId, eventId, true, default);
        Assert.Equal("Sent", result!.Status);
        var message = Assert.Single(sender.Messages);
        Assert.Equal("Einladung für Ada: Jahresempfang", message.Subject);
        Assert.Contains("Jahresempfang am 01.06.2027 18:00 in Vereinsheim", message.Body);
        Assert.Contains("für Ada Lovelace", message.Body);
        Assert.Contains($"?mitgliederbereich=1#termin={eventId}", message.Body);
        Assert.Contains("Nummer: 4711", message.Body);
        var attachment = Assert.Single(message.Attachments!);
        Assert.EndsWith(".ics", attachment.FileName);
        var log = Assert.Single(await db.EmailLogs.AsNoTracking().ToListAsync());
        Assert.Equal(message.Subject, log.Subject);
        Assert.Equal(message.Body, log.Body);
        Assert.Equal("events", log.Module);
    }

    /// <summary>Verwendet zugeordnete Vorlagen für Eingangsbestätigung und Aufnahmebestätigung von Mitgliedsanträgen.</summary>
    [Fact]
    public async Task AdmissionEmailsUseAssignedTemplates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein", actorId);
        var mainContributionId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();
        db.Groups.Add(new Group
        {
            GroupId = departmentId, OrganizationId = organizationId, Name = "Tennis",
            IsActive = true, ShowInAdmissionForm = true
        });
        db.ContributionGroups.Add(new ContributionGroup
        {
            ContributionGroupId = mainContributionId, OrganizationId = organizationId, Name = "Hauptbeitrag",
            AnnualAmount = 100m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main"
        });
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var notificationService = new NotificationEmailService(db);
        var confirmationTemplate = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Eingang", Subject = "Eingang {{Vorname}}", Body = "Vorgang {{Vorgangsnummer}} bei {{Organisation}}"
        }, default);
        var approvalTemplate = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Aufnahme", Subject = "Willkommen {{Name}}",
            Body = "Beitrag {{Beitrag}} / Abteilungen {{Abteilungen}} / Mandat {{Mandatsreferenz}} / {{Organisation}}"
        }, default);
        await notificationService.AssignAsync(organizationId, actorId, "AdmissionSubmissionConfirmation",
            new NotificationEmailTemplateRequest { EmailTemplateId = confirmationTemplate.EmailTemplateId }, default);
        await notificationService.AssignAsync(organizationId, actorId, "AdmissionApproval",
            new NotificationEmailTemplateRequest { EmailTemplateId = approvalTemplate.EmailTemplateId }, default);
        var sender = new TestEmailSender();
        var service = new AdmissionService(db, sender, notificationService);
        var form = await service.CreateFormAsync(organizationId, actorId, new AdmissionFormRequest("Aufnahme", [
            new AdmissionFormField("firstName", "Vorname", true),
            new AdmissionFormField("lastName", "Nachname", true),
            new AdmissionFormField("primaryEmail", "E-Mail", true)
        ], null, true, null), default);
        var submission = await service.SubmitAsync(form.AdmissionFormId, new AdmissionSubmissionRequest(
            new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["departmentIds"] = departmentId.ToString()
            }, "notification-template"), default);
        Assert.NotNull(submission);
        Assert.Equal("Sent", submission!.ConfirmationEmailStatus);
        var confirmation = Assert.Single(sender.Messages);
        Assert.Equal("Eingang Ada", confirmation.Subject);
        Assert.Contains($"Vorgang {submission.AdmissionRequestId} bei Testverein", confirmation.Body);
        await service.ApproveRequestAsync(organizationId, actorId, submission.AdmissionRequestId,
            new AdmissionDecisionRequest("Aufgenommen", new DateOnly(2026, 2, 1), mainContributionId), default);
        Assert.Equal(2, sender.Messages.Count);
        var approval = sender.Messages.Last();
        Assert.Equal("Willkommen Ada Lovelace", approval.Subject);
        Assert.Contains("Beitrag Hauptbeitrag", approval.Body);
        Assert.Contains("Abteilungen Tennis", approval.Body);
        Assert.Contains("Mandat ", approval.Body);
        var logs = await db.EmailLogs.AsNoTracking().OrderBy(item => item.SentAt).ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.Equal(confirmation.Subject, logs[0].Subject);
        Assert.Equal(approval.Subject, logs[1].Subject);
    }

    /// <summary>Verwendet die Einladungsvorlage in Oberfläche und maskiert den Link im Protokoll.</summary>
    [Fact]
    public async Task MemberInvitationRendersTemplateAndMasksLinkInLog()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqlite(connection);
        await db.Database.MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid(); var memberId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein", actorId);
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", FirstName = "Ada",
            LastName = "Lovelace", PrimaryEmail = "ada@example.invalid", Status = "Active"
        });
        await db.SaveChangesAsync();
        var templateService = new EmailTemplateService(db);
        var notificationService = new NotificationEmailService(db);
        var template = await templateService.CreateAsync(organizationId, actorId, new EmailTemplateRequest
        {
            Name = "Einladung", Subject = "Einladung {{Vorname}}", Body = "Hallo {{Name}}, Link: {{Link}}"
        }, default);
        await notificationService.AssignAsync(organizationId, actorId, "MemberInvitation",
            new NotificationEmailTemplateRequest { EmailTemplateId = template.EmailTemplateId }, default);

        var sender = new RecordingInvitationSender();
        var access = new MemberAccessService(db, sender, notificationService);
        Assert.True(await access.InviteAsync(organizationId, actorId, memberId, default));
        var log = Assert.Single(await db.EmailLogs.AsNoTracking().ToListAsync());
        Assert.Equal("Einladung Ada", log.Subject);
        Assert.Contains("Hallo Ada Lovelace, Link: [Link geschwärzt]", log.Body);
        Assert.DoesNotContain(sender.Token!, log.Body);

        var emailSender = new TestEmailSender();
        var smtpSender = new SmtpMemberInvitationSender(emailSender, new TestSmtpSettings(), new TestEnvironment(),
            db, notificationService);
        await smtpSender.SendAsync(organizationId, "ada@example.invalid", sender.Token!, default);
        var message = Assert.Single(emailSender.Messages);
        Assert.Equal("Einladung Ada", message.Subject);
        Assert.Contains($"#mitgliedseinladung={sender.Token}", message.Body);
    }

    /// <summary>Erstellt eine relationale SQLite-Datenbank mit allen Migrationen im Speicher.</summary>
    private static WeVereinDbContext CreateSqlite(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);

    /// <summary>Legt eine Organisation und ein aktives Administrationskonto für Tests an.</summary>
    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId, string name, Guid actorId)
    {
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = name, TimeZone = "UTC" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "actor" });
    }

    /// <summary>Erfasst Testnachrichten samt Anhängen ohne Netzwerkversand.</summary>
    private sealed class TestEmailSender : IEmailSender
    {
        public List<UiTestEmailMessage> Messages { get; } = [];

        /// <summary>Sendet ohne Anhang und erfasst die Nachricht.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
            CancellationToken cancellationToken) =>
            SendAsync(organizationId, recipientEmail, subject, body, [], cancellationToken);

        /// <summary>Erfasst die Nachricht mit Anhängen.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
            IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken)
        {
            Messages.Add(new UiTestEmailMessage(organizationId, recipientEmail, subject, body, attachments.ToArray()));
            return Task.CompletedTask;
        }
    }

    /// <summary>Liefert eine vollständige SMTP-Konfiguration für Versandtests.</summary>
    private sealed class TestSmtpSettings : ISmtpSettingsService
    {
        /// <summary>Liefert in Tests keine gespeicherten Einstellungen.</summary>
        public Task<SmtpSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Ändert in Tests keine Einstellungen.</summary>
        public Task<SmtpSettingsResponse> UpdateAsync(Guid organizationId, Guid actorId,
            SmtpSettingsUpdateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <summary>Liefert eine vollständige effektive SMTP-Konfiguration mit öffentlicher Basis-URL.</summary>
        public Task<EffectiveSmtpSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken) =>
            Task.FromResult(new EffectiveSmtpSettings("smtp.test.invalid", 587, "verein@example.invalid",
                "https://example.invalid", null, null, false));
    }

    /// <summary>Erfasst Einladungstoken ohne tatsächlichen Versand.</summary>
    private sealed class RecordingInvitationSender : IMemberInvitationSender
    {
        public string? Token { get; private set; }

        /// <summary>Speichert das zuletzt erzeugte Einladungstoken.</summary>
        public Task SendAsync(Guid organizationId, string email, string token, CancellationToken cancellationToken)
        {
            Token = token;
            return Task.CompletedTask;
        }
    }

    /// <summary>Stellt für den SMTP-Einladungsversand eine einfache Testumgebung bereit.</summary>
    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "WeVerein.Api.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Production";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>Verschlüsselt Testpasswörter ohne Data Protection.</summary>
    private sealed class TestProtector : ISmtpSettingsProtector
    {
        /// <summary>Fügt dem Klartext eine Testkennung voran.</summary>
        public string Protect(string password) => "enc:" + password;

        /// <summary>Entfernt die Testkennung beim Lesen.</summary>
        public string Unprotect(string encryptedPassword) =>
            encryptedPassword.StartsWith("enc:") ? encryptedPassword[4..] : throw new SmtpConfigurationException("Ungültig");
    }
}
