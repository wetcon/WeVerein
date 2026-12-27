using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Lib.Net.Http.WebPush;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Bindet das Browserabonnement an die aktuelle Mitgliedersitzung.</summary>
public sealed record DeviceRequest(string Label, string Endpoint, string P256dh, string Auth);

/// <summary>Ermittelt das Gerät über eine geschützte, vom Sitzungscookie unabhängige Kennung.</summary>
internal static class BrowserDevice
{
    internal const string Cookie = "WeVerein.Push";

    /// <summary>Verhindert das Unterschieben einer fremden Gerätekennung.</summary>
    internal static IDataProtector Protector(HttpContext context) => context.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Cookie);

    /// <summary>Behandelt fehlende oder veraltete Cookies wie ein unbekanntes Gerät.</summary>
    internal static Guid? Current(HttpContext context)
    {
        if (!context.Request.Cookies.TryGetValue(Cookie, out var value)) return null;
        try { return Guid.Parse(Protector(context).Unprotect(value)); }
        catch (CryptographicException) { return null; }
    }

    /// <summary>Beendet bei Wechsel oder Abmeldung auch ausstehende Zustellungen an diesen Browser.</summary>
    internal static async Task ReleaseAsync(HttpContext context, Guid? keep = null)
    {
        if (Current(context) is not Guid id) return;
        var db = context.RequestServices.GetRequiredService<WeVereinDbContext>();
        var device = await db.PushDevices.FindAsync(id);
        if (device?.MemberAccountId == keep) return;
        if (device != null)
        {
            db.PushDevices.Remove(device);
            await db.SaveChangesAsync();
        }
        context.Response.Cookies.Delete(Cookie);
    }
}

/// <summary>Beschränkt Hinweise, Kanäle und Geräte auf den angemeldeten Mitgliederzugang.</summary>
[ApiController, Route("api/notifications"), Authorize(Policy = "MemberPortal")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(
    WeVereinDbContext db, IMemberPortalService portal, PushTransport push, IWebPushSettingsService webPushSettings) : ControllerBase
{
    private Guid AccountId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Liefert die Organisation des angemeldeten Mitgliedskontos für die VAPID-Konfiguration.</summary>
    private async Task<Guid> AccountOrganizationAsync(CancellationToken ct) =>
        await EventNotices.Active(db).Where(a => a.MemberAccountId == AccountId)
            .Select(a => a.OrganizationId).SingleAsync(ct);

    /// <summary>Filtert vor Zählung und Seiteneinteilung nach aktueller Terminsichtbarkeit.</summary>
    private async Task<List<EventNotice>> VisibleAsync(Guid? id, CancellationToken ct)
    {
        var account = await EventNotices.Active(db).SingleAsync(a => a.MemberAccountId == AccountId, ct);
        var groups = await new EventService(db).ActiveGroupIdsAsync(account.OrganizationId, account.MemberId, ct);
        var rows = await db.EventNotices.Include(n => n.Event).Where(n => n.MemberAccountId == account.MemberAccountId &&
            n.OrganizationId == account.OrganizationId && n.Event.OrganizationId == account.OrganizationId &&
            (id == null ? n.ShowInInbox : n.EventNoticeId == id))
            .OrderByDescending(n => n.CreatedAt).ThenBy(n => n.EventNoticeId).ToListAsync(ct);
        return rows.Where(n => EventService.IsVisible(n.Event, groups)).ToList();
    }

    /// <summary>Liefert einen Ausschnitt der persönlichen Zeitleiste ohne vertrauliche Absagegründe.</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct, bool unread = false, int page = 1)
    {
        if (page is < 1 or > 100000) return BadRequest();
        var visible = await VisibleAsync(null, ct);
        var filtered = visible.Where(n => !unread || n.ReadAt == null).ToList();
        return Ok(new { unreadCount = visible.Count(n => n.ReadAt == null), total = filtered.Count,
            items = filtered.Skip((page - 1) * 25).Take(25).Select(n => new { id = n.EventNoticeId, n.Kind,
                n.CreatedAt, n.ReadAt, n.Changes, n.Event.Title, n.Event.StartsAt }) });
    }

    /// <summary>Löst auch verdeckte Push-Referenzen erst nach der Zugriffsprüfung auf.</summary>
    [HttpPost("{id:guid}/open")]
    public async Task<IActionResult> Open(Guid id, CancellationToken ct)
    {
        var notice = (await VisibleAsync(id, ct)).SingleOrDefault();
        if (notice == null) return NotFound(new { message = "Dieser Inhalt ist nicht verfügbar." });
        notice.ReadAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(new { notice.EventId });
    }

    /// <summary>Markiert ausschließlich die zu Beginn sichtbaren Hinweise.</summary>
    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var notice in await VisibleAsync(null, ct)) notice.ReadAt ??= now;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Liefert die derzeit unterstützten Kanäle und die öffentliche Push-Konfiguration.</summary>
    [HttpGet("preferences")]
    public async Task<IActionResult> Preferences(CancellationToken ct)
    {
        var preference = await portal.GetPreferencesAsync(AccountId, ct);
        var effective = await webPushSettings.GetEffectiveAsync(await AccountOrganizationAsync(ct), ct);
        return Ok(new { enabled = push.IsEnabled(effective), simulated = push.Simulated, publicKey = effective.PublicKey,
            channels = EventNotices.Channels.ToDictionary(k => k,
                k => preference.NotificationSettings.GetValueOrDefault(k, k.EndsWith("Inbox"))) });
    }

    /// <summary>Unterbindet ausstehende Aufträge beim Abschalten eines Kanals.</summary>
    [HttpPut("preferences")]
    public async Task<IActionResult> Save(Dictionary<string, bool> channels, CancellationToken ct)
    {
        var effective = await webPushSettings.GetEffectiveAsync(await AccountOrganizationAsync(ct), ct);
        if (channels.Keys.Any(k => !EventNotices.Channels.Contains(k) || (k.EndsWith("Push") && channels[k] && !push.IsEnabled(effective)))) return BadRequest();
        var off = channels.Where(p => !p.Value && p.Key.EndsWith("Push")).Select(p => p.Key[..^4]).ToArray();
        if (off.Length > 0)
            foreach (var job in await db.PushDeliveries.Where(x => x.Notice.MemberAccountId == AccountId && x.Status == "Pending" && off.Contains(x.Notice.Kind)).ToListAsync(ct))
                job.Status = "Cancelled";
        await portal.UpdateNotificationSettingsAsync(AccountId, new PortalPreferenceUpdateRequest { NotificationSettings = channels }, ct);
        return NoContent();
    }

    /// <summary>Verwendet nur aktuelle Geräte der eigenen Organisation und Betriebsart.</summary>
    private IQueryable<PushDevice> Devices() => db.PushDevices.Where(d => d.MemberAccountId == AccountId && d.Simulated == push.Simulated &&
        db.MemberAccounts.Any(a => a.MemberAccountId == d.MemberAccountId && a.OrganizationId == d.OrganizationId));

    /// <summary>Gibt ausschließlich Anzeigedaten zurück.</summary>
    [HttpGet("devices")]
    public async Task<IActionResult> ListDevices(CancellationToken ct)
    {
        var current = BrowserDevice.Current(HttpContext);
        return Ok(await Devices().Select(d => new { id = d.PushDeviceId, d.Label, d.CreatedAt, current = d.PushDeviceId == current }).ToListAsync(ct));
    }

    /// <summary>Registriert ein Browserabonnement nach ausdrücklicher Freigabe.</summary>
    [HttpPost("devices")]
    public async Task<IActionResult> Register(DeviceRequest input, CancellationToken ct)
    {
        var account = await EventNotices.Active(db).SingleAsync(x => x.MemberAccountId == AccountId, ct);
        var effective = await webPushSettings.GetEffectiveAsync(account.OrganizationId, ct);
        if (!push.IsEnabled(effective) || string.IsNullOrWhiteSpace(input.Label) || input.Label.Length > 80 || input.Endpoint.Length > 4096) return BadRequest();
        if (!push.Simulated)
        {
            if (!PushTransport.Supported(input.Endpoint) || input.P256dh.Length != 87 || input.Auth.Length != 22) return BadRequest();
            try
            {
                if (WebEncoders.Base64UrlDecode(input.P256dh)[0] != 4 || WebEncoders.Base64UrlDecode(input.Auth).Length != 16) return BadRequest();
            }
            catch (FormatException) { return BadRequest(); }
        }
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.Endpoint)));
        var device = await db.PushDevices.SingleOrDefaultAsync(x => x.EndpointHash == hash, ct);
        if (device != null && (device.MemberAccountId != AccountId || device.Simulated != push.Simulated)) return Conflict();
        if (device == null)
        {
            device = new PushDevice { MemberAccountId = AccountId, OrganizationId = account.OrganizationId, CreatedAt = DateTimeOffset.UtcNow,
                Simulated = push.Simulated, EndpointHash = hash, Label = input.Label, ProtectedSubscription = "" };
            db.PushDevices.Add(device);
        }
        if (BrowserDevice.Current(HttpContext) is Guid previous && previous != device.PushDeviceId && await db.PushDevices.FindAsync(previous) is { } old)
            db.PushDevices.Remove(old);
        device.Label = input.Label.Trim();
        device.ProtectedSubscription = push.Protect(new PushSubscription { Endpoint = input.Endpoint,
            Keys = new Dictionary<string, string> { ["p256dh"] = input.P256dh, ["auth"] = input.Auth } });
        await db.SaveChangesAsync(ct);
        Response.Cookies.Append(BrowserDevice.Cookie, BrowserDevice.Protector(HttpContext).Protect(device.PushDeviceId.ToString()),
            new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = Request.IsHttps, MaxAge = TimeSpan.FromDays(365) });
        return NoContent();
    }

    /// <summary>Widerruft die Registrierung einschließlich offener Zustellungen.</summary>
    [HttpDelete("devices/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        var device = await Devices().SingleOrDefaultAsync(d => d.PushDeviceId == id, ct);
        if (device == null) return NotFound();
        db.PushDevices.Remove(device);
        await db.SaveChangesAsync(ct);
        if (BrowserDevice.Current(HttpContext) == id) Response.Cookies.Delete(BrowserDevice.Cookie);
        return NoContent();
    }

    /// <summary>Sendet einen neutralen Test ohne persönlichen Listeneintrag.</summary>
    [HttpPost("devices/{id:guid}/test")]
    public async Task<IActionResult> Test(Guid id, CancellationToken ct)
    {
        var device = await Devices().SingleOrDefaultAsync(d => d.PushDeviceId == id, ct);
        if (device == null) return NotFound();
        var effective = await webPushSettings.GetEffectiveAsync(device.OrganizationId, ct);
        var result = await push.SendAsync(device, null, effective, Guid.NewGuid(), 1, DateTimeOffset.UtcNow, ct);
        if (result == PushResult.Invalid) { db.PushDevices.Remove(device); await db.SaveChangesAsync(ct); }
        return result == PushResult.Accepted ? Ok(new { message = push.Simulated ? "Versand simuliert" : "Vom Push-Dienst angenommen." }) : StatusCode(502);
    }
}
