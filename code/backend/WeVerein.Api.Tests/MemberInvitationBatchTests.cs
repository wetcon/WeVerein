using System.Net.Mail;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Vorschau, Hintergrundverarbeitung, Fehlerbehandlung und Wiederholung von Massen-Einladungen.</summary>
public sealed class MemberInvitationBatchTests
{
    /// <summary>Wählt Empfänger serverseitig aus, weist ungültige Auswahlen ab und verarbeitet einen Lauf im Hintergrund.</summary>
    [Fact]
    public async Task PreviewAndBatchSelectEligibleMembersAndBlockConcurrentRuns()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid();
        var otherOrg = Guid.NewGuid();
        var actor = Guid.NewGuid();
        db.Organizations.AddRange(new Organization { OrganizationId = org, Name = "Verein" },
            new Organization { OrganizationId = otherOrg, Name = "Fremder Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        var free = NewMember(org, "frei@example.invalid", "Frei");
        var invited = NewMember(org, "alt@example.invalid", "Eingeladen");
        var required = NewMember(org, "erforderlich@example.invalid", "Erforderlich");
        var revoked = NewMember(org, "widerruf@example.invalid", "Widerrufen", consent: "Revoked");
        var former = NewMember(org, "ehemalig@example.invalid", "Ehemalig", status: "Former");
        var activeAccount = NewMember(org, "aktiv@example.invalid", "Aktiv");
        var blocked = NewMember(org, "gesperrt@example.invalid", "Gesperrt");
        var invalid = NewMember(org, "keine-adresse", "Ungültig");
        var duplicateOne = NewMember(org, "doppelt@example.invalid", "Doppelt Eins");
        var duplicateTwo = NewMember(org, "doppelt@example.invalid", "Doppelt Zwei");
        var conflict = NewMember(org, "belegt@example.invalid", "Belegt");
        var deleted = NewMember(org, "geloescht@example.invalid", "Gelöscht");
        deleted.IsDeleted = true;
        var otherMember = NewMember(otherOrg, "belegt@example.invalid", "Fremd");
        db.Members.AddRange(free, invited, required, revoked, former, activeAccount, blocked, invalid,
            duplicateOne, duplicateTwo, conflict, deleted, otherMember);
        db.MemberAccounts.AddRange(
            NewAccount(org, invited.MemberId, "alt@example.invalid", invitationHash: "ALTERHASH", expires: DateTimeOffset.UtcNow.AddHours(2)),
            NewAccount(org, required.MemberId, "erforderlich@example.invalid"),
            NewAccount(org, activeAccount.MemberId, "aktiv@example.invalid", verifiedAt: DateTimeOffset.UtcNow),
            NewAccount(org, blocked.MemberId, "gesperrt@example.invalid", blocked: true),
            NewAccount(otherOrg, otherMember.MemberId, "belegt@example.invalid", verifiedAt: DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        var sender = new RecordingSender();
        var settings = new TestSmtpSettings();
        var access = new MemberAccessService(db, sender);
        var batches = new MemberInvitationBatchService(db, access, settings);
        var selectedIds = new[]
        {
            free.MemberId, invited.MemberId, required.MemberId, revoked.MemberId, former.MemberId,
            activeAccount.MemberId, blocked.MemberId, invalid.MemberId, duplicateOne.MemberId,
            duplicateTwo.MemberId, conflict.MemberId, deleted.MemberId
        };
        var filter = new MemberListQuery { VisibleColumns = ["firstName", "lastName"] };

        var preview = await batches.PreviewAsync(org,
            new MemberInvitationSelectionRequest(filter, selectedIds), default);

        Assert.Equal(4, preview.EligibleCount);
        Assert.Equal(8, preview.SkippedCount);
        Assert.Equal(new[] { "frei@example.invalid", "alt@example.invalid", "erforderlich@example.invalid", "widerruf@example.invalid" }.OrderBy(email => email),
            preview.Recipients.Select(item => item.Email).OrderBy(email => email));
        var reasons = preview.Skipped.ToDictionary(item => item.MemberId, item => item.Reason);
        Assert.Equal("MemberInactive", reasons[former.MemberId]);
        Assert.Equal("AlreadyActive", reasons[activeAccount.MemberId]);
        Assert.Equal("Blocked", reasons[blocked.MemberId]);
        Assert.Equal("InvalidEmail", reasons[invalid.MemberId]);
        Assert.Equal("DuplicateEmail", reasons[duplicateOne.MemberId]);
        Assert.Equal("DuplicateEmail", reasons[duplicateTwo.MemberId]);
        Assert.Equal("EmailConflict", reasons[conflict.MemberId]);
        Assert.Equal("MemberDeleted", reasons[deleted.MemberId]);
        var selectAllPreview = await batches.PreviewAsync(org,
            new MemberInvitationSelectionRequest(filter, null, true, [blocked.MemberId]), default);
        Assert.Equal(4, selectAllPreview.EligibleCount);
        Assert.Equal(6, selectAllPreview.SkippedCount);
        Assert.DoesNotContain(selectAllPreview.Skipped, item => item.MemberId == blocked.MemberId);
        Assert.Equal(4, selectAllPreview.Recipients.Count);
        Assert.Equal(5, await db.MemberAccounts.AsNoTracking().CountAsync());
        Assert.Empty(await db.MemberInvitationBatches.AsNoTracking().ToListAsync());

        await Assert.ThrowsAsync<ArgumentException>(() => batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(filter, selectedIds, false), default));
        await Assert.ThrowsAsync<ArgumentException>(() => batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(filter, [former.MemberId], true), default));
        Assert.Empty(await db.MemberInvitationBatches.AsNoTracking().ToListAsync());

        var started = await batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(filter, selectedIds, true), default);
        Assert.Equal("Queued", started.Status);
        Assert.Equal((12, 4, 0, 0, 8), (started.Counts.TotalCount, started.Counts.PendingCount,
            started.Counts.SentCount, started.Counts.FailedCount, started.Counts.SkippedCount));
        await Assert.ThrowsAsync<MemberInvitationConflictException>(() => batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(filter, [free.MemberId], true), default));

        await batches.ProcessPendingAsync(default);

        var detail = await batches.GetAsync(org, started.MemberInvitationBatchId, default);
        Assert.NotNull(detail);
        Assert.Equal("Completed", detail.Batch.Status);
        Assert.Equal((12, 0, 4, 0, 8), (detail.Batch.Counts.TotalCount, detail.Batch.Counts.PendingCount,
            detail.Batch.Counts.SentCount, detail.Batch.Counts.FailedCount, detail.Batch.Counts.SkippedCount));
        Assert.Equal(4, detail.Items.Count(item => item.Status == "Sent"));
        Assert.Equal("Frei Test", detail.Items.Single(item => item.MemberId == free.MemberId).Name);
        Assert.Equal("MemberInactive", detail.Items.Single(item => item.MemberId == former.MemberId).Reason);
        Assert.Null(await batches.GetAsync(otherOrg, started.MemberInvitationBatchId, default));
        Assert.Empty(await batches.ListAsync(otherOrg, default));
        Assert.Single(await batches.ListAsync(org, default));

        Assert.Equal(4, sender.Sent.Count);
        var sentLogs = await db.EmailLogs.AsNoTracking().Where(log => log.Module == "member-portal" &&
            log.Status == "Sent").ToListAsync();
        Assert.Equal(4, sentLogs.Count);
        Assert.All(sentLogs, log => Assert.Contains("[Link geschwärzt]", log.Body));
        Assert.All(sentLogs, log => Assert.DoesNotContain(sender.Sent.First().Token, log.Body ?? ""));
        var accounts = await db.MemberAccounts.AsNoTracking().ToListAsync();
        Assert.Contains(accounts, account => account.MemberId == free.MemberId);
        Assert.Equal(4, accounts.Count(account => account.OrganizationId == org && account.InvitationHash is not null));
        Assert.NotEqual("ALTERHASH", accounts.Single(account => account.MemberId == invited.MemberId).InvitationHash);
        var auditActions = await db.AuditEntries.AsNoTracking().Select(entry => entry.Action).ToListAsync();
        Assert.Contains("MemberInvitationBatchStarted", auditActions);
        Assert.Contains("MemberInvitationBatchCompleted", auditActions);
        Assert.Equal(4, auditActions.Count(action => action == "MemberInvited"));
    }

    /// <summary>Setzt einen Lauf nach Teilfehlern fort, überspringt zwischenzeitlich Ausgetretene und wiederholt nur Fehlgeschlagene.</summary>
    [Fact]
    public async Task BatchContinuesAfterFailureAndRetriesOnlyFailedRecipients()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid();
        var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        var okOne = NewMember(org, "ok1@example.invalid", "Ok Eins");
        var failed = NewMember(org, "fehler@example.invalid", "Fehler");
        var okTwo = NewMember(org, "ok2@example.invalid", "Ok Zwei");
        var laterFormer = NewMember(org, "spaeter@example.invalid", "Später");
        db.Members.AddRange(okOne, failed, okTwo, laterFormer);
        await db.SaveChangesAsync();
        var sender = new RecordingSender();
        sender.FailEmails.Add("fehler@example.invalid");
        var batches = new MemberInvitationBatchService(db, new MemberAccessService(db, sender), new TestSmtpSettings());
        var filter = new MemberListQuery { VisibleColumns = ["firstName", "lastName"] };
        var memberIds = new[] { okOne.MemberId, failed.MemberId, okTwo.MemberId, laterFormer.MemberId };
        var started = await batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(filter, memberIds, true), default);
        laterFormer.Status = "Former";
        await db.SaveChangesAsync();

        await batches.ProcessPendingAsync(default);

        var first = await batches.GetAsync(org, started.MemberInvitationBatchId, default);
        Assert.NotNull(first);
        Assert.Equal("PartiallyFailed", first.Batch.Status);
        Assert.Equal((4, 2, 1, 1), (first.Batch.Counts.TotalCount, first.Batch.Counts.SentCount,
            first.Batch.Counts.FailedCount, first.Batch.Counts.SkippedCount));
        Assert.Equal("Skipped", first.Items.Single(item => item.MemberId == laterFormer.MemberId).Status);
        Assert.Equal("MemberInactive", first.Items.Single(item => item.MemberId == laterFormer.MemberId).Reason);
        var failedItem = first.Items.Single(item => item.MemberId == failed.MemberId);
        Assert.Equal("Failed", failedItem.Status);
        Assert.False(string.IsNullOrWhiteSpace(failedItem.ErrorMessage));
        Assert.Contains(await db.AuditEntries.AsNoTracking().ToListAsync(), entry => entry.Action == "MemberInvitationFailed");
        Assert.Contains(await db.EmailLogs.AsNoTracking().ToListAsync(), log => log.Recipient == "fehler@example.invalid" &&
            log.Status == "Failed" && log.Module == "member-portal");
        Assert.DoesNotContain(await db.EmailLogs.AsNoTracking().ToListAsync(), log => log.Recipient == "spaeter@example.invalid");

        await Assert.ThrowsAsync<ArgumentException>(() => batches.RetryFailedAsync(org, actor,
            started.MemberInvitationBatchId, new MemberInvitationBatchRetryRequest(false), default));
        var retry = await batches.RetryFailedAsync(org, actor, started.MemberInvitationBatchId,
            new MemberInvitationBatchRetryRequest(true), default);
        Assert.NotNull(retry);
        Assert.NotEqual(started.MemberInvitationBatchId, retry.MemberInvitationBatchId);
        Assert.Equal(started.MemberInvitationBatchId, retry.RetryOfMemberInvitationBatchId);
        Assert.Equal((1, 1), (retry.Counts.TotalCount, retry.Counts.PendingCount));
        var originalAfterRetry = await batches.GetAsync(org, started.MemberInvitationBatchId, default);
        Assert.Equal("PartiallyFailed", originalAfterRetry!.Batch.Status);
        Assert.Equal(1, originalAfterRetry.Batch.Counts.FailedCount);

        sender.FailEmails.Clear();
        await batches.ProcessPendingAsync(default);

        var retried = await batches.GetAsync(org, retry.MemberInvitationBatchId, default);
        Assert.NotNull(retried);
        Assert.Equal("Completed", retried.Batch.Status);
        Assert.Equal(1, retried.Batch.Counts.SentCount);
        Assert.Equal("PartiallyFailed", (await batches.GetAsync(org, started.MemberInvitationBatchId, default))!.Batch.Status);
        await Assert.ThrowsAsync<ArgumentException>(() => batches.RetryFailedAsync(org, actor,
            retry.MemberInvitationBatchId, new MemberInvitationBatchRetryRequest(true), default));
        Assert.Null(await batches.RetryFailedAsync(org, actor, Guid.NewGuid(),
            new MemberInvitationBatchRetryRequest(true), default));
    }

    /// <summary>Verweigert den Start ohne gültige SMTP-Konfiguration und beendet einen vollständig fehlgeschlagenen Lauf als Failed.</summary>
    [Fact]
    public async Task BatchRequiresSmtpConfigurationAndEndsFailedWhenAllRecipientsFail()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid();
        var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        var member = NewMember(org, "fehler@example.invalid", "Fehler");
        db.Members.Add(member);
        await db.SaveChangesAsync();
        var sender = new RecordingSender();
        sender.FailEmails.Add("fehler@example.invalid");
        var settings = new TestSmtpSettings { Complete = false };
        var batches = new MemberInvitationBatchService(db, new MemberAccessService(db, sender), settings);
        var filter = new MemberListQuery { VisibleColumns = ["firstName", "lastName"] };

        await Assert.ThrowsAsync<SmtpConfigurationException>(() => batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(filter, [member.MemberId], true), default));
        Assert.Empty(await db.MemberInvitationBatches.AsNoTracking().ToListAsync());

        settings.Complete = true;
        var started = await batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(filter, [member.MemberId], true), default);
        await batches.ProcessPendingAsync(default);

        var detail = await batches.GetAsync(org, started.MemberInvitationBatchId, default);
        Assert.NotNull(detail);
        Assert.Equal("Failed", detail.Batch.Status);
        Assert.Equal((1, 1, 0), (detail.Batch.Counts.TotalCount, detail.Batch.Counts.FailedCount,
            detail.Batch.Counts.SentCount));
        Assert.DoesNotContain(await db.EmailLogs.AsNoTracking().ToListAsync(), log => log.Status == "Sent");
        Assert.Contains(await db.EmailLogs.AsNoTracking().ToListAsync(), log => log.Status == "Failed");
    }

    /// <summary>Berücksichtigt den Gruppenfilter bei der Empfängerauswahl und lehnt ungültige Gruppen ab.</summary>
    [Fact]
    public async Task PreviewRespectsGroupFilterAndRejectsInvalidGroup()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid();
        var actor = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "admin" });
        var tennis = new Group { GroupId = Guid.NewGuid(), OrganizationId = org, Name = "Tennis" };
        var member = NewMember(org, "gruppe@example.invalid", "Gruppe");
        var other = NewMember(org, "andere@example.invalid", "Andere");
        db.Groups.Add(tennis);
        db.Members.AddRange(member, other);
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = org, GroupId = tennis.GroupId, MemberId = member.MemberId
        });
        await db.SaveChangesAsync();
        var sender = new RecordingSender();
        var batches = new MemberInvitationBatchService(db, new MemberAccessService(db, sender), new TestSmtpSettings());
        var filter = new MemberListQuery { VisibleColumns = ["firstName", "lastName"], GroupId = tennis.GroupId };

        var preview = await batches.PreviewAsync(org, new MemberInvitationSelectionRequest(filter, null, true), default);

        Assert.Equal(new[] { "gruppe@example.invalid" }, preview.Recipients.Select(item => item.Email));
        Assert.DoesNotContain(preview.Skipped, item => item.MemberId == other.MemberId);
        var invalidFilter = new MemberListQuery { VisibleColumns = ["firstName", "lastName"], GroupId = Guid.NewGuid() };
        await Assert.ThrowsAsync<ArgumentException>(() => batches.PreviewAsync(org,
            new MemberInvitationSelectionRequest(invalidFilter, null, true), default));
        await Assert.ThrowsAsync<ArgumentException>(() => batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(invalidFilter, null, true), default));
    }

    /// <summary>Berücksichtigt den Ehrungsfilter bei der Empfängerauswahl und lehnt fremde Ehrungen ab.</summary>
    [Fact]
    public async Task PreviewRespectsHonorFilterAndRejectsForeignHonor()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync();
        var org = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var foreignOrg = Guid.NewGuid();
        db.Organizations.AddRange(
            new Organization { OrganizationId = org, Name = "Verein" },
            new Organization { OrganizationId = foreignOrg, Name = "Fremdverein" });
        var honor = new Honor { HonorId = Guid.NewGuid(), OrganizationId = org, Name = "Ehrenmitglied", FeeExemptionScope = "None" };
        var foreignHonor = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = foreignOrg, Name = "Fremd", FeeExemptionScope = "None"
        };
        var member = NewMember(org, "ehrung@example.invalid", "Ehrung");
        var other = NewMember(org, "andere@example.invalid", "Andere");
        db.Honors.AddRange(honor, foreignHonor);
        db.Members.AddRange(member, other);
        db.MemberHonors.Add(new MemberHonor
        {
            MemberHonorId = Guid.NewGuid(), OrganizationId = org, MemberId = member.MemberId, HonorId = honor.HonorId
        });
        await db.SaveChangesAsync();
        var sender = new RecordingSender();
        var batches = new MemberInvitationBatchService(db, new MemberAccessService(db, sender), new TestSmtpSettings());
        var filter = new MemberListQuery
        {
            VisibleColumns = ["firstName", "lastName"], HonorIds = [honor.HonorId]
        };

        var preview = await batches.PreviewAsync(org, new MemberInvitationSelectionRequest(filter, null, true), default);

        Assert.Equal(new[] { "ehrung@example.invalid" }, preview.Recipients.Select(item => item.Email));
        Assert.DoesNotContain(preview.Skipped, item => item.MemberId == other.MemberId);
        var invalidFilter = new MemberListQuery
        {
            VisibleColumns = ["firstName", "lastName"], HonorIds = [foreignHonor.HonorId]
        };
        await Assert.ThrowsAsync<ArgumentException>(() => batches.PreviewAsync(org,
            new MemberInvitationSelectionRequest(invalidFilter, null, true), default));
        await Assert.ThrowsAsync<ArgumentException>(() => batches.StartAsync(org, actor,
            new MemberInvitationBatchCreateRequest(invalidFilter, null, true), default));
    }

    /// <summary>Erzeugt ein aktives Mitglied mit der angegebenen E-Mail-Adresse für die Massen-Einladungstests.</summary>
    private static Member NewMember(Guid organizationId, string? email, string firstName, string status = "Active",
        string consent = "Unknown") =>
        new()
        {
            MemberId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberType = "Person",
            FirstName = firstName,
            LastName = "Test",
            Status = status,
            PrimaryEmail = email,
            EmailConsentStatus = consent
        };

    /// <summary>Legt ein Mitgliederkonto mit optionalem Einladungs- oder Verifikationszustand an.</summary>
    private static MemberAccount NewAccount(Guid organizationId, Guid memberId, string email, string? invitationHash = null,
        DateTimeOffset? expires = null, DateTimeOffset? verifiedAt = null, bool blocked = false) =>
        new()
        {
            MemberAccountId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            InvitationHash = invitationHash,
            InvitationExpiresAt = expires,
            VerifiedAt = verifiedAt,
            IsBlocked = blocked
        };

    /// <summary>Erfasst versendete Einladungstokens und kann gezielte Zustellfehler simulieren.</summary>
    private sealed class RecordingSender : IMemberInvitationSender
    {
        public List<(string Email, string Token)> Sent { get; } = [];
        public HashSet<string> FailEmails { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Speichert das Testtoken oder wirft einen simulierten SMTP-Fehler.</summary>
        public Task SendAsync(Guid organizationId, string email, string token, CancellationToken cancellationToken)
        {
            if (FailEmails.Contains(email)) throw new SmtpException("Zustellung fehlgeschlagen.");
            Sent.Add((email, token));
            return Task.CompletedTask;
        }
    }

    /// <summary>Liefert für Tests eine vollständige oder absichtlich unvollständige SMTP-Konfiguration.</summary>
    private sealed class TestSmtpSettings : ISmtpSettingsService
    {
        public bool Complete { get; set; } = true;

        /// <summary>Wird in diesen Tests nicht benötigt.</summary>
        public Task<SmtpSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        /// <summary>Wird in diesen Tests nicht benötigt.</summary>
        public Task<SmtpSettingsResponse> UpdateAsync(Guid organizationId, Guid actorId,
            SmtpSettingsUpdateRequest request, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        /// <summary>Liefert eine effektive SMTP-Konfiguration entsprechend dem Testzustand.</summary>
        public Task<EffectiveSmtpSettings> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken) =>
            Task.FromResult(Complete
                ? new EffectiveSmtpSettings("smtp.test.invalid", 587, "verein@example.invalid", "https://example.invalid", null, null, false)
                : new EffectiveSmtpSettings("", 0, "", "", null, null, false));
    }
}
