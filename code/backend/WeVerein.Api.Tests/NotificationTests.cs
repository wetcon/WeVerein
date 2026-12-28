using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die vollständige Verarbeitung in einer isolierten SQLite-Datenbank ohne Netzwerkzugriff.</summary>
public sealed class NotificationTests : IDisposable
{
    private readonly WeVereinDbContext db = new(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite("Data Source=:memory:").Options);
    private readonly Guid org = Guid.NewGuid(), actor = Guid.NewGuid();
    private readonly Clock clock = new();
    private readonly HostApplicationBuilder hostBuilder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing", DisableDefaults = true });
    private readonly IWebPushSettingsProtector protector = new DataProtectionWebPushSettingsProtector(new EphemeralDataProtectionProvider());
    private readonly ServiceProvider services = new ServiceCollection().BuildServiceProvider();
    private readonly PushTransport push;
    private readonly IWebPushSettingsService webPushSettings;

    /// <summary>Steuert die Versandzeit ohne Wartezeiten.</summary>
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow.AddSeconds(30);
        /// <summary>Liefert die Zeit des aktuellen Testschritts.</summary>
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Konfiguriert den simulierten Transport ohne reale Schlüssel.</summary>
    private static PushTransport Simulation(string environment)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environment, DisableDefaults = true });
        builder.Configuration["WebPush:Mode"] = "Simulation";
        return new PushTransport(builder.Configuration, builder.Environment, new EphemeralDataProtectionProvider());
    }

    /// <summary>Erzeugt einen leeren Testverein mit aktivem Mitglied.</summary>
    public NotificationTests()
    {
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        hostBuilder.Configuration["WebPush:Mode"] = "Simulation";
        push = new PushTransport(hostBuilder.Configuration, hostBuilder.Environment, new EphemeralDataProtectionProvider());
        webPushSettings = new WebPushSettingsService(db, hostBuilder.Configuration, protector);
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Users.Add(new Administrator { Id = actor, OrganizationId = org, UserName = "Trainer", NormalizedUserName = "TRAINER" });
        db.SaveChanges();
    }

    /// <summary>Erzeugt einen verifizierten Zugang und optional die zugehörigen Testgeräte.</summary>
    private MemberAccount Account(int devices = 0)
    {
        var id = Guid.NewGuid();
        var account = new MemberAccount { OrganizationId = org, MemberId = id, MemberAccountId = Guid.NewGuid(), VerifiedAt = DateTimeOffset.UtcNow,
            Email = $"{id}@example.invalid", NormalizedEmail = $"{id}@EXAMPLE.INVALID" };
        db.Members.Add(new Member { MemberId = id, OrganizationId = org, MemberType = "Person", Status = "Active" });
        db.MemberAccounts.Add(account);
        if (devices > 0) db.PortalPreferences.Add(new PortalPreference { OrganizationId = org, MemberId = id,
            NotificationSettings = """{"ChangedPush":true,"CancelledPush":true,"email":false}""" });
        for (var i = 0; i < devices; i++) db.PushDevices.Add(new PushDevice { OrganizationId = org, MemberAccountId = account.MemberAccountId,
            Simulated = true, Label = i.ToString(), EndpointHash = Guid.NewGuid().ToString(), ProtectedSubscription = "" });
        db.SaveChanges();
        return account;
    }

    /// <summary>Erstellt die API für das angegebene Mitglied.</summary>
    private NotificationsController Api(MemberAccount member) => new(db, new MemberPortalService(db), push, webPushSettings)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, member.MemberAccountId.ToString())], "MemberPortal")) } }
    };

    /// <summary>Erzeugt einen neuen Hintergrunddienst wie beim Neustart.</summary>
    private PushWorker Worker() => new(services.GetRequiredService<IServiceScopeFactory>(), push, clock,
        NullLogger<PushWorker>.Instance, hostBuilder.Configuration, protector);

    /// <summary>Erstellt einen Termin und speichert eine verbindliche Zusage.</summary>
    private async Task<EventResponse> Training(MemberAccount member)
    {
        var events = new EventService(db, push);
        var result = await events.CreateEventAsync(org, actor, new EventRequest("Training", clock.Now.AddHours(2), clock.Now.AddHours(3)), default);
        await events.RespondToEventAsync(member.MemberAccountId, result.EventId, "Confirmed", default);
        return result;
    }

    /// <summary>Schließt versehentlichen Testbetrieb in Produktion aus.</summary>
    [Fact]
    public void RejectsProductionSimulation() => Assert.Throws<InvalidOperationException>(() => Simulation("Production"));

    /// <summary>Prüft das Upgrade und die Rückkehr zur gesicherten SQLite-Vorgängerversion.</summary>
    [Fact]
    public async Task UpgradePreservesExistingEvents()
    {
        await using var legacy = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite("Data Source=:memory:").Options);
        await legacy.Database.OpenConnectionAsync();
        await legacy.GetService<IMigrator>().MigrateAsync("20261227153500_NormalizeMeetingAgendaItemGuids");
        legacy.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        await legacy.SaveChangesAsync();
        var id = Guid.NewGuid();
        await legacy.Database.ExecuteSqlAsync($"INSERT INTO Events (EventId, OrganizationId, Title, StartsAt, EndsAt) VALUES ({id}, {org}, 'Training', 1, 2)");
        var database = (SqliteConnection)legacy.Database.GetDbConnection();
        await using var backup = new SqliteConnection("Data Source=:memory:");
        await backup.OpenAsync();
        database.BackupDatabase(backup);
        await legacy.Database.MigrateAsync();
        var item = await legacy.Events.SingleAsync();
        Assert.Equal(id, item.EventId);
        Assert.Null(item.CancelledAt);
        Assert.Empty(legacy.EventNotices);
        backup.BackupDatabase(database);
        await using var command = database.CreateCommand();
        command.CommandText = "SELECT Title FROM Events WHERE EventId = $id";
        command.Parameters.AddWithValue("$id", id);
        Assert.Equal("Training", await command.ExecuteScalarAsync());
        Assert.Equal("20261227153500_NormalizeMeetingAgendaItemGuids", (await legacy.Database.GetAppliedMigrationsAsync()).Last());
    }

    /// <summary>Fängt die vollständig vorbereitete Web-Push-Anfrage lokal vor dem Netzwerk ab.</summary>
    private sealed class LocalPushHandler : HttpMessageHandler
    {
        public string? Scheme { get; private set; }
        public string? Encoding { get; private set; }
        /// <summary>Erfasst nur die verwendeten Standards und bestätigt die Annahme.</summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Scheme = request.Headers.Authorization?.Scheme;
            Encoding = request.Content?.Headers.ContentEncoding.SingleOrDefault();
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Created));
        }
    }

    /// <summary>Prüft den echten Bibliotheksaufruf mit flüchtigen Testschlüsseln und lokalem HTTP-Empfänger.</summary>
    [Fact]
    public async Task WebPushUsesVapidAndEncryptedPayload()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        using var server = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = server.ExportParameters(true);
        builder.Configuration["WebPush:PublicKey"] = WebEncoders.Base64UrlEncode(new byte[] { 4 }.Concat(key.Q.X!).Concat(key.Q.Y!).ToArray());
        builder.Configuration["WebPush:PrivateKey"] = WebEncoders.Base64UrlEncode(key.D!);
        builder.Configuration["WebPush:Subject"] = "mailto:verein@example.invalid";
        var handler = new LocalPushHandler();
        using var transport = new PushTransport(builder.Configuration, builder.Environment, new EphemeralDataProtectionProvider(), handler);
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var point = browser.ExportParameters(false).Q;
        var subscription = new Lib.Net.Http.WebPush.PushSubscription { Endpoint = "https://web.push.apple.com/test", Keys = new Dictionary<string, string>
        {
            ["auth"] = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)),
            ["p256dh"] = WebEncoders.Base64UrlEncode(new byte[] { 4 }.Concat(point.X!).Concat(point.Y!).ToArray())
        } };
        var device = new PushDevice { Label = "Browser", EndpointHash = "test", ProtectedSubscription = transport.Protect(subscription) };
        var effective = await new WebPushSettingsService(db, builder.Configuration, protector).GetEffectiveAsync(org, default);
        Assert.Equal(PushResult.Accepted, await transport.SendAsync(device, null, effective, Guid.NewGuid(), 1, clock.Now, default));
        Assert.Equal("vapid", handler.Scheme, ignoreCase: true);
        Assert.Equal("aes128gcm", handler.Encoding);
    }

    /// <summary>Prüft, dass in der Administration gespeicherte VAPID-Schlüssel verschlüsselt abgelegt und sofort vom Versand verwendet werden.</summary>
    [Fact]
    public async Task AdminVapidSettingsAreEncryptedAndUsedForDelivery()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing", DisableDefaults = true });
        var handler = new LocalPushHandler();
        using var transport = new PushTransport(builder.Configuration, builder.Environment, new EphemeralDataProtectionProvider(), handler);
        var settings = new WebPushSettingsService(db, builder.Configuration, protector);
        using var server = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = server.ExportParameters(true);
        var publicKey = WebEncoders.Base64UrlEncode(new byte[] { 4 }.Concat(key.Q.X!).Concat(key.Q.Y!).ToArray());
        var privateKey = WebEncoders.Base64UrlEncode(key.D!);
        var otherPublic = WebEncoders.Base64UrlEncode([4, .. key.Q.X!.Reverse(), .. key.Q.Y!]);
        await Assert.ThrowsAsync<ArgumentException>(() => settings.UpdateAsync(org, actor, new WebPushSettingsUpdateRequest
            { PublicKey = publicKey, Subject = "mailto:verein@example.invalid", PrivateKey = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)) }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => settings.UpdateAsync(org, actor, new WebPushSettingsUpdateRequest
            { PublicKey = otherPublic, Subject = "mailto:verein@example.invalid", PrivateKey = privateKey }, default));
        var saved = await settings.UpdateAsync(org, actor, new WebPushSettingsUpdateRequest
            { PublicKey = publicKey, Subject = "mailto:verein@example.invalid", PrivateKey = privateKey }, default);
        Assert.Equal(publicKey, saved.PublicKey);
        Assert.True(saved.HasPrivateKey);
        Assert.True(saved.IsConfigured);
        Assert.False(saved.UsesFallback);
        var stored = await db.OrganizationWebPushSettings.AsNoTracking().SingleAsync();
        Assert.DoesNotContain(privateKey, stored.EncryptedPrivateKey!);
        Assert.DoesNotContain(privateKey, (await db.AuditEntries.SingleAsync()).ChangeSummary);
        var effective = await settings.GetEffectiveAsync(org, default);
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var point = browser.ExportParameters(false).Q;
        var subscription = new Lib.Net.Http.WebPush.PushSubscription { Endpoint = "https://web.push.apple.com/stored", Keys = new Dictionary<string, string>
        {
            ["auth"] = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)),
            ["p256dh"] = WebEncoders.Base64UrlEncode([4, .. point.X!, .. point.Y!])
        } };
        var device = new PushDevice { Label = "Browser", EndpointHash = "stored", ProtectedSubscription = transport.Protect(subscription) };
        Assert.Equal(PushResult.Accepted, await transport.SendAsync(device, null, effective, Guid.NewGuid(), 1, clock.Now, default));
        Assert.Equal("vapid", handler.Scheme, ignoreCase: true);
        var member = Account();
        var preferences = Assert.IsType<OkObjectResult>(await Api(member).Preferences(default));
        Assert.Contains(publicKey, System.Text.Json.JsonSerializer.Serialize(preferences.Value));
        var updated = await settings.UpdateAsync(org, actor, new WebPushSettingsUpdateRequest
            { PublicKey = publicKey, Subject = "https://verein.example/kontakt" }, default);
        Assert.True(updated.HasPrivateKey);
        Assert.Equal("https://verein.example/kontakt", updated.Subject);
        var cleared = await settings.UpdateAsync(org, actor, new WebPushSettingsUpdateRequest
            { PublicKey = publicKey, Subject = "https://verein.example/kontakt", ClearPrivateKey = true }, default);
        Assert.False(cleared.HasPrivateKey);
        Assert.False(cleared.IsConfigured);
    }

    /// <summary>Prüft, dass ein nicht mehr entschlüsselbarer privater VAPID-Schlüssel ersetzt oder entfernt werden kann.</summary>
    [Fact]
    public async Task WebPushSettingsUpdateReplacesUndecryptablePrivateKey()
    {
        var (publicKey, privateKey) = WebPushKeyPairGenerator.Generate();
        db.OrganizationWebPushSettings.Add(new OrganizationWebPushSettings
        {
            OrganizationId = org, PublicKey = publicKey, EncryptedPrivateKey = "stale",
            Subject = "mailto:verein@example.invalid", UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actor
        });
        await db.SaveChangesAsync();
        var settings = new WebPushSettingsService(db, hostBuilder.Configuration, protector);
        await Assert.ThrowsAsync<WebPushConfigurationException>(() => settings.GetAsync(org, default));
        await Assert.ThrowsAsync<WebPushConfigurationException>(() => settings.UpdateAsync(org, actor,
            new WebPushSettingsUpdateRequest { PublicKey = publicKey, Subject = "https://verein.example/kontakt" }, default));
        var saved = await settings.UpdateAsync(org, actor, new WebPushSettingsUpdateRequest
            { PublicKey = publicKey, Subject = "mailto:verein@example.invalid", PrivateKey = privateKey }, default);
        Assert.True(saved.HasPrivateKey);
        Assert.True(saved.IsConfigured);
        Assert.Equal(privateKey, (await settings.GetEffectiveAsync(org, default)).PrivateKey);
        var stored = await db.OrganizationWebPushSettings.SingleAsync();
        stored.EncryptedPrivateKey = "stale";
        await db.SaveChangesAsync();
        var cleared = await settings.UpdateAsync(org, actor, new WebPushSettingsUpdateRequest
            { PublicKey = publicKey, Subject = "mailto:verein@example.invalid", ClearPrivateKey = true }, default);
        Assert.False(cleared.HasPrivateKey);
        Assert.False(cleared.IsConfigured);
        Assert.Contains(await db.AuditEntries.Select(item => item.ChangeSummary).ToListAsync(),
            summary => summary.Contains("PrivateKey", StringComparison.Ordinal));
    }

    /// <summary>Prüft Empfängerkreis, Wiederholungen, Leseschutz und gesperrte Teilnahme.</summary>
    [Fact]
    public async Task CancellationTargetsConfirmedAndUnansweredOnce()
    {
        var confirmed = Account(); var invited = Account(); var declined = Account(); var other = Account();
        var item = await Training(confirmed);
        var events = new EventService(db, push);
        await events.RespondToEventAsync(declined.MemberAccountId, item.EventId, "Declined", default);
        var invitation = new EventInvitation { OrganizationId = org, EventId = item.EventId, RequestedBy = actor, Status = "Sent" };
        db.EventInvitations.Add(invitation);
        foreach (var member in new[] { invited, declined }) db.EventInvitationRecipients.Add(new EventInvitationRecipient
            { EventInvitationId = invitation.EventInvitationId, MemberId = member.MemberId, OrganizationId = org });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => events.CancelAsync(org, actor, item.EventId, new(true, new string('a', 501)), default));
        Assert.False(await events.CancelAsync(Guid.NewGuid(), actor, item.EventId, new(true, null), default));
        for (var i = 0; i < 2; i++) Assert.True(await events.CancelAsync(org, actor, item.EventId, new(true, "Regen"), default));
        Assert.Equal(2, await db.EventNotices.CountAsync());
        Assert.Single(db.EventNotices.Where(x => x.MemberAccountId == invited.MemberAccountId));
        var notice = await db.EventNotices.SingleAsync(x => x.MemberAccountId == confirmed.MemberAccountId);
        Assert.Single(db.AuditEntries.Where(x => x.Action == "EventCancelled"));
        Assert.Empty(db.PushDeliveries);
        Assert.IsType<NotFoundObjectResult>(await Api(other).Open(notice.EventNoticeId, default));
        Assert.Null(notice.ReadAt);
        Assert.IsType<OkObjectResult>(await Api(confirmed).Open(notice.EventNoticeId, default));
        Assert.NotNull(notice.ReadAt);
        await Assert.ThrowsAsync<EventConflictException>(() => events.RespondToEventAsync(confirmed.MemberAccountId, item.EventId, "Declined", default));
        clock.Now = clock.Now.AddDays(31);
        await Worker().ProcessAsync(db, default);
        Assert.Single(db.EventNotices);
        clock.Now = clock.Now.AddDays(60);
        await Worker().ProcessAsync(db, default);
        Assert.Empty(db.EventNotices);
    }

    /// <summary>Prüft Fehlerisolation, Wiederaufnahme und erneute Zustellung nach einer, fünf und 30 Minuten.</summary>
    [Fact]
    public async Task RetriesOnlyPendingDevicesAfterRestart()
    {
        var account = Account(3);
        var item = await Training(account);
        var ids = await db.PushDevices.OrderBy(d => d.Label).Select(d => d.PushDeviceId).ToListAsync();
        push.Responses[ids[0]] = new([PushResult.Retry, PushResult.Retry, PushResult.Retry, PushResult.Accepted]);
        push.Responses[ids[1]] = new([PushResult.Invalid]);
        await new EventService(db, push).CancelAsync(org, actor, item.EventId, new(true, "Regen"), default);
        Assert.Equal(3, await db.PushDeliveries.CountAsync());
        var start = clock.Now;
        foreach (var minutes in new[] { 0, 1, 6, 36, 37 })
        {
            clock.Now = start.AddMinutes(minutes);
            await Worker().ProcessAsync(db, default);
        }
        Assert.Equal(new[] { 0d, 1d, 6d, 36d }, push.Attempts.Where(a => a.Device == ids[0]).Select(a => (a.Time - start).TotalMinutes));
        Assert.Equal(6, push.Attempts.Count);
        Assert.Equal(2, await db.PushDevices.CountAsync());
        Assert.Equal(2, await db.PushDeliveries.CountAsync(x => x.Status == "Accepted"));
        Assert.Null((await db.EventNotices.SingleAsync()).ReadAt);
    }

    /// <summary>Prüft Ersetzung, Kanalwiderruf, Profilerhalt und Wegfall des Gruppenrechts.</summary>
    [Fact]
    public async Task ChangesRespectChannelsAndCurrentRights()
    {
        var account = Account(1);
        var item = await Training(account);
        var events = new EventService(db, push);
        foreach (var minutes in new[] { 0, 10, 20 })
            await events.UpdateEventAsync(org, actor, item.EventId, new EventRequest("Training", item.StartsAt.AddMinutes(minutes), item.EndsAt) { Description = "Text" }, default);
        Assert.Equal(2, await db.EventNotices.CountAsync());
        Assert.Single(db.PushDeliveries.Where(d => d.Status == "Pending"));
        var api = Api(account);
        Assert.IsType<BadRequestResult>(await api.Save(new() { ["ChangedEmail"] = true }, default));
        await api.Save(new() { ["ChangedPush"] = false }, default);
        await api.Save(new() { ["ChangedPush"] = true }, default);
        Assert.Contains("\"email\":false", (await db.PortalPreferences.SingleAsync()).NotificationSettings);
        await Worker().ProcessAsync(db, default);
        Assert.Empty(push.Attempts);
        await events.UpdateEventAsync(org, actor, item.EventId, new EventRequest("Training", item.StartsAt.AddMinutes(30), item.EndsAt), default);
        var source = await db.Events.SingleAsync();
        source.Visibility = "Group";
        await db.SaveChangesAsync();
        await Worker().ProcessAsync(db, default);
        Assert.Empty(push.Attempts);
        Assert.IsType<NotFoundObjectResult>(await api.Open((await db.EventNotices.FirstAsync()).EventNoticeId, default));
    }

    /// <summary>Entfernt Testdaten und simulierte Übergaben nach jedem Test.</summary>
    public void Dispose() { db.Dispose(); push.Dispose(); services.Dispose(); }
}
