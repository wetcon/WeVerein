using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;

namespace WeVerein.Api.Services;

/// <summary>Verarbeitet fällige Aufträge aus der gemeinsamen SQLite-Datenbank der Installation.</summary>
public sealed class PushWorker(
    IServiceScopeFactory scopes, PushTransport transport, TimeProvider clock, ILogger<PushWorker> log,
    IConfiguration configuration, IWebPushSettingsProtector protector) : BackgroundService
{
    private DateTimeOffset cleanupAt;

    /// <summary>Setzt offene Aufträge nach Neustarts fort und isoliert Fehler je Durchlauf.</summary>
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
                await ProcessAsync(db, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested) { log.LogWarning("Benachrichtigungen konnten nicht verarbeitet werden. Neuer Versuch folgt."); }
            await Task.Delay(TimeSpan.FromSeconds(5), clock, ct);
        }
    }

    /// <summary>Bereinigt alte Hinweise und liest jedes Versandziel unmittelbar vor der Übergabe erneut.</summary>
    public async Task ProcessAsync(WeVereinDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (now >= cleanupAt)
        {
            var read = now.AddDays(-30);
            var unread = now.AddDays(-90);
            await db.EventNotices.Where(n => n.ReadAt <= read || (n.ReadAt == null && n.CreatedAt <= unread)).ExecuteDeleteAsync(ct);
            await db.PushDevices.Where(d => !EventNotices.Active(db).Any(a => a.MemberAccountId == d.MemberAccountId && a.OrganizationId == d.OrganizationId)).ExecuteDeleteAsync(ct);
            cleanupAt = now.AddDays(1);
        }
        var ids = await db.PushDeliveries.Where(x => x.Status == "Pending" && x.NextAttemptAt <= now)
            .OrderBy(x => x.NextAttemptAt).Select(x => x.PushDeliveryId).Take(100).ToListAsync(ct);
        foreach (var id in ids)
        {
            db.ChangeTracker.Clear();
            var job = await db.PushDeliveries.Include(x => x.Device).Include(x => x.Notice).ThenInclude(n => n.Event)
                .SingleOrDefaultAsync(x => x.PushDeliveryId == id && x.Status == "Pending", ct);
            if (job == null) continue;
            now = clock.GetUtcNow();
            var n = job.Notice;
            var a = await EventNotices.Recipients(db, n.Event).SingleOrDefaultAsync(x => x.MemberAccountId == n.MemberAccountId, ct);
            var prefs = a == null ? null : await db.PortalPreferences.SingleOrDefaultAsync(x => x.OrganizationId == n.OrganizationId && x.MemberId == a.MemberId, ct);
            if (n.ExpiresAt <= now || n.Event.EndsAt <= now) job.Status = "Expired";
            else if (a == null || a.OrganizationId != n.OrganizationId || job.Device.MemberAccountId != n.MemberAccountId ||
                job.Device.OrganizationId != n.OrganizationId || job.Device.Simulated != transport.Simulated ||
                n.EventKey != n.Event.Revision || !EventNotices.Enabled(prefs, n.Kind + "Push") ||
                !EventService.IsVisible(n.Event, await new EventService(db).ActiveGroupIdsAsync(a.OrganizationId, a.MemberId, ct))) job.Status = "Cancelled";
            else
            {
                var settingsService = new WebPushSettingsService(db, configuration, protector);
                var settings = transport.Simulated
                    ? new EffectiveWebPushSettings("", null, "", false)
                    : await settingsService.GetEffectiveAsync(n.OrganizationId, ct);
                if (!transport.IsEnabled(settings))
                {
                    job.Status = "Failed";
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                var result = await transport.SendAsync(job.Device, n, settings, id, ++job.Attempts, now, ct);
                if (result == PushResult.Invalid) db.PushDevices.Remove(job.Device);
                else if (result == PushResult.Retry && job.Attempts <= 3)
                {
                    job.NextAttemptAt = now.AddMinutes(job.Attempts switch { 1 => 1, 2 => 5, _ => 30 });
                    if (job.NextAttemptAt >= n.ExpiresAt) job.Status = "Expired";
                }
                else job.Status = result == PushResult.Accepted ? "Accepted" : "Failed";
            }
            await db.SaveChangesAsync(ct);
        }
    }
}
