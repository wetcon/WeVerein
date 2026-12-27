using System.Text;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Empfängerkreis, iCalendar-Versand, Protokollierung und Wiederholung von Termineinladungen.</summary>
public sealed class EventInvitationTests
{
    /// <summary>Leitet Empfänger aus der Sichtbarkeit ab, überspringt ungültige Mitglieder und versendet iCalendar-Anhänge.</summary>
    [Fact]
    public async Task PublicInvitationPreviewAndSendCreateLogsAttachmentsAndAudit()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var locationId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Admin", "Konto", "admin@example.invalid");
        SeedMember(db, organizationId, Guid.NewGuid(), "Ada", "Lovelace", "ada@example.invalid");
        SeedMember(db, organizationId, Guid.NewGuid(), "Grace", "Hopper", "grace@example.invalid");
        SeedMember(db, organizationId, Guid.NewGuid(), "Ohne", "Mail", null);
        SeedMember(db, organizationId, Guid.NewGuid(), "Widerruf", "Kontakt", "widerruf@example.invalid", consent: "Revoked");
        SeedMember(db, organizationId, Guid.NewGuid(), "Gelöscht", "Mitglied", "gel@example.invalid", deleted: true);
        db.Locations.Add(new Location
        {
            LocationId = locationId, OrganizationId = organizationId, Name = "Vereinsheim",
            Address = "Hauptstraße 1"
        });
        var eventItem = new Event
        {
            EventId = eventId, OrganizationId = organizationId, Title = "Jahresempfang",
            Description = "Mitglieder willkommen", StartsAt = new DateTimeOffset(2027, 6, 1, 18, 0, 0, TimeSpan.Zero),
            EndsAt = new DateTimeOffset(2027, 6, 1, 20, 0, 0, TimeSpan.Zero), LocationId = locationId,
            Visibility = "Internal"
        };
        db.Events.Add(eventItem);
        var adaId = db.Members.Local.Single(member => member.FirstName == "Ada").MemberId;
        db.EventParticipations.Add(new EventParticipation
        {
            EventParticipationId = Guid.NewGuid(), OrganizationId = organizationId, EventId = eventId,
            MemberId = adaId, Status = "Confirmed", RespondedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var sender = new TestSender();
        var smtp = new TestSmtpSettings();
        var service = new EventInvitationService(db, smtp, sender);

        var preview = await service.PreviewAsync(organizationId, eventId, CancellationToken.None);
        Assert.NotNull(preview);
        Assert.False(preview!.IsResend);
        Assert.Equal(2, preview.RecipientCount);
        Assert.Equal(3, preview.SkippedCount);
        Assert.Contains(preview.Recipients, item => item.Email == "ada@example.invalid");
        Assert.Contains(preview.Recipients, item => item.Email == "grace@example.invalid");
        Assert.Contains(preview.Skipped, item => item.Name == "Ohne Mail" && item.Reason.Contains("E-Mail-Adresse"));
        Assert.Contains(preview.Skipped, item => item.Name == "Widerruf Kontakt" && item.Reason.Contains("widerrufen"));
        Assert.Contains(preview.Skipped, item => item.Name == "Gelöscht Mitglied" && item.Reason.Contains("gelöscht"));
        Assert.Empty(sender.Messages);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SendAsync(organizationId, actorId, eventId, false, CancellationToken.None));
        var result = await service.SendAsync(organizationId, actorId, eventId, true, CancellationToken.None);
        Assert.Equal("Sent", result!.Status);
        Assert.Equal(2, result.SentCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(2, sender.Messages.Count);
        var message = sender.Messages.First(item => item.Recipient == "ada@example.invalid");
        Assert.Contains("Einladung", message.Subject);
        Assert.Contains($"?mitgliederbereich=1#termin={eventId}", message.Body);
        var attachment = Assert.Single(message.Attachments!);
        Assert.EndsWith(".ics", attachment.FileName);
        Assert.Equal("text/calendar", attachment.ContentType);
        var calendar = Encoding.UTF8.GetString(attachment.Content);
        Assert.Contains("BEGIN:VCALENDAR", calendar);
        Assert.Contains("SUMMARY:Jahresempfang", calendar);
        Assert.Contains("DTSTART:20270601T180000Z", calendar);
        Assert.Contains("DTEND:20270601T200000Z", calendar);
        Assert.Contains("LOCATION:Vereinsheim\\, Hauptstraße 1", calendar);
        var logs = await db.EmailLogs.Where(log => log.OrganizationId == organizationId).ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, log =>
        {
            Assert.Equal("events", log.Module);
            Assert.Equal("Event", log.RelatedEntityType);
            Assert.Equal(eventId, log.RelatedEntityId);
            Assert.Equal("Sent", log.Status);
        });
        var invitation = await db.EventInvitations.SingleAsync();
        Assert.Equal(4, await db.EventInvitationRecipients.CountAsync(r => r.EventInvitationId == invitation.EventInvitationId));
        Assert.True(await db.EventInvitationRecipients.AnyAsync(r => db.Members.Any(m => m.MemberId == r.MemberId && m.PrimaryEmail == null)));
        Assert.Equal("Sent", invitation.Status);
        Assert.Equal(2, invitation.RecipientCount);
        Assert.Equal(3, invitation.SkippedCount);
        Assert.Equal(actorId, invitation.RequestedBy);
        var audit = await db.AuditEntries.SingleAsync(entry => entry.OrganizationId == organizationId &&
            entry.Action == "EventInvitationSent");
        Assert.Equal(actorId, audit.AdministratorId);
        Assert.Equal(eventId, audit.EntityId);
        Assert.Contains("2 Empfänger", audit.ChangeSummary);

        var afterSend = await service.PreviewAsync(organizationId, eventId, CancellationToken.None);
        Assert.True(afterSend!.IsResend);
        Assert.Equal(0, afterSend.RecipientCount);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SendAsync(organizationId, actorId, eventId, true, CancellationToken.None));
    }

    /// <summary>Sendet bei einer Wiederholung ausschließlich zuletzt fehlgeschlagene Empfänger und protokolliert Fehler.</summary>
    [Fact]
    public async Task FailedRecipientsAreRetriedAndGroupVisibilityIsRespected()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Admin", "Konto", "admin@example.invalid");
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();
        var linusId = Guid.NewGuid();
        SeedMember(db, organizationId, adaId, "Ada", "Lovelace", "ada@example.invalid");
        SeedMember(db, organizationId, graceId, "Grace", "Hopper", "grace@example.invalid");
        SeedMember(db, organizationId, linusId, "Linus", "Test", "linus@example.invalid");
        SeedMember(db, organizationId, Guid.NewGuid(), "Nicht", "Gruppe", "aussen@example.invalid");
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Vorstand" });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        db.GroupAssignments.AddRange(
            new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId,
                MemberId = graceId, ValidFrom = today.AddDays(-1)
            },
            new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId,
                MemberId = linusId, ValidFrom = today.AddDays(-1)
            },
            new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId,
                MemberId = adaId, ValidFrom = today.AddDays(-5), ValidUntil = today.AddDays(-1)
            });
        db.Events.Add(new Event
        {
            EventId = eventId, OrganizationId = organizationId, Title = "Vorstandssitzung",
            StartsAt = DateTimeOffset.UtcNow.AddDays(2), EndsAt = DateTimeOffset.UtcNow.AddDays(2).AddHours(1),
            Visibility = "Group", TargetGroupIds = System.Text.Json.JsonSerializer.Serialize(new[] { groupId })
        });
        await db.SaveChangesAsync();
        var sender = new TestSender { FailFor = "grace@example.invalid" };
        var service = new EventInvitationService(db, new TestSmtpSettings(), sender);

        var preview = await service.PreviewAsync(organizationId, eventId, CancellationToken.None);
        Assert.Equal(2, preview!.RecipientCount);
        Assert.Contains(preview.Recipients, item => item.Email == "grace@example.invalid");
        Assert.Contains(preview.Recipients, item => item.Email == "linus@example.invalid");
        var partiallyFailed = await service.SendAsync(organizationId, actorId, eventId, true, CancellationToken.None);
        Assert.Equal("PartiallyFailed", partiallyFailed!.Status);
        Assert.Equal(1, partiallyFailed.SentCount);
        Assert.Equal(1, partiallyFailed.FailedCount);
        Assert.Equal(2, await db.EmailLogs.CountAsync());
        var failedLog = await db.EmailLogs.SingleAsync(log => log.Status == "Failed");
        Assert.Equal("grace@example.invalid", failedLog.Recipient);
        Assert.Equal("SMTP nicht erreichbar", failedLog.ErrorMessage);
        Assert.Contains(await db.EmailLogs.Where(log => log.Status == "Sent").ToListAsync(),
            log => log.Recipient == "linus@example.invalid");

        sender.FailFor = null;
        var retryPreview = await service.PreviewAsync(organizationId, eventId, CancellationToken.None);
        Assert.True(retryPreview!.IsResend);
        Assert.Equal("grace@example.invalid", Assert.Single(retryPreview.Recipients).Email);
        var retried = await service.SendAsync(organizationId, actorId, eventId, true, CancellationToken.None);
        Assert.Equal("Sent", retried!.Status);
        Assert.Equal(1, retried.SentCount);
        Assert.Equal(3, await db.EmailLogs.CountAsync());
        Assert.Equal(2, await db.EventInvitations.CountAsync());
        Assert.Equal(["linus@example.invalid", "grace@example.invalid"],
            sender.Messages.Select(message => message.Recipient).ToArray());
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank für einen Testfall.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    /// <summary>Legt eine Organisation mit fester Zeitzone im Testkontext an.</summary>
    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId, string name) =>
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId,
            Name = name,
            TimeZone = "Europe/Berlin",
            CreatedAt = DateTimeOffset.UtcNow
        });

    /// <summary>Legt ein Administrationskonto im Testkontext an.</summary>
    private static void SeedAdministrator(
        WeVereinDbContext db, Guid organizationId, Guid administratorId, string firstName, string lastName, string email) =>
        db.Users.Add(new Administrator
        {
            Id = administratorId,
            OrganizationId = organizationId,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            FirstName = firstName,
            LastName = lastName,
            Status = "Active"
        });

    /// <summary>Legt ein Mitglied mit E-Mail und Einwilligungsstatus im Testkontext an.</summary>
    private static void SeedMember(
        WeVereinDbContext db, Guid organizationId, Guid memberId, string firstName, string lastName,
        string? email, string consent = "Unknown", bool deleted = false) =>
        db.Members.Add(new Member
        {
            MemberId = memberId,
            OrganizationId = organizationId,
            MemberType = "Person",
            FirstName = firstName,
            LastName = lastName,
            PrimaryEmail = email,
            EmailConsentStatus = consent,
            Status = "Active",
            IsDeleted = deleted,
            EntryDate = new DateOnly(2020, 1, 1)
        });

    /// <summary>Erfasst Testnachrichten samt Anhängen ohne Netzwerkversand.</summary>
    private sealed class TestSender : IEmailSender
    {
        public List<UiTestEmailMessage> Messages { get; } = [];
        public string? FailFor { get; set; }

        /// <summary>Sendet ohne Anhang und erfasst die Nachricht.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
            CancellationToken cancellationToken) =>
            SendAsync(organizationId, recipientEmail, subject, body, [], cancellationToken);

        /// <summary>Erfasst die Nachricht mit Anhängen oder simuliert einen SMTP-Fehler.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body,
            IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken)
        {
            if (string.Equals(FailFor, recipientEmail, StringComparison.OrdinalIgnoreCase))
                throw new System.Net.Mail.SmtpException("SMTP nicht erreichbar");
            Messages.Add(new UiTestEmailMessage(organizationId, recipientEmail, subject, body, attachments.ToArray()));
            return Task.CompletedTask;
        }
    }

    /// <summary>Liefert eine vollständige SMTP-Konfiguration für Tests.</summary>
    private sealed class TestSmtpSettings : ISmtpSettingsService
    {
        /// <summary>Liefert die Testkonfiguration ohne Passwort.</summary>
        public Task<SmtpSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Ändert keine Einstellungen im Test.</summary>
        public Task<SmtpSettingsResponse> UpdateAsync(
            Guid organizationId, Guid actorId, SmtpSettingsUpdateRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>Liefert eine vollständige effektive SMTP-Konfiguration mit öffentlicher Basis-URL.</summary>
        public Task<EffectiveSmtpSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken) =>
            Task.FromResult(new EffectiveSmtpSettings("smtp.test.invalid", 587, "verein@example.invalid",
                "https://example.invalid", null, null, false));
    }
}
