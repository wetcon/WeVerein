using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet persönliche Abo-Adressen und liefert öffentliche und persönliche Kalenderfeeds.</summary>
[ApiController]
[Route("api/calendar-subscriptions")]
public sealed class CalendarSubscriptionController(WeVereinDbContext db, IEventService events, IDataProtectionProvider protection) : ControllerBase
{
    private readonly IDataProtector protector = protection.CreateProtector("WeVerein.CalendarSubscription.v1");

    /// <summary>Liefert die öffentlichen und gegebenenfalls persönlichen Abo-Pfade der Mitgliedersitzung.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet]
    public async Task<IActionResult> Links(CancellationToken ct)
    {
        var account = await CurrentAccountAsync(ct);
        if (account is null) return Forbid();
        return LinksResponse(account);
    }

    /// <summary>Erzeugt oder erneuert den geheimen persönlichen Link und widerruft den bisherigen.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPost("personal")]
    public async Task<IActionResult> Renew(CancellationToken ct)
    {
        var account = await CurrentAccountAsync(ct);
        if (account is null) return Forbid();
        account.EncryptedCalendarToken = protector.Protect(WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)));
        await db.SaveChangesAsync(ct);
        return LinksResponse(account);
    }

    /// <summary>Widerruft den persönlichen Link, ohne Termine oder das öffentliche Abo zu ändern.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpDelete("personal")]
    public async Task<IActionResult> Revoke(CancellationToken ct)
    {
        var account = await CurrentAccountAsync(ct);
        if (account is null) return Forbid();
        account.EncryptedCalendarToken = null;
        await db.SaveChangesAsync(ct);
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    /// <summary>Liefert ausschließlich nicht abgesagte öffentliche Vereinstermine einer Organisation.</summary>
    [AllowAnonymous]
    [HttpGet("public/{organizationId:guid}/calendar.ics")]
    public async Task<IActionResult> Public(Guid organizationId, CancellationToken ct)
    {
        if (!await db.Organizations.AnyAsync(x => x.OrganizationId == organizationId, ct)) return NotFound();
        var entries = await db.Events.AsNoTracking().Include(x => x.Location)
            .Where(x => x.OrganizationId == organizationId && x.Visibility == "Public" && x.CancelledAt == null)
            .OrderBy(x => x.StartsAt).ToListAsync(ct);
        return Feed(entries.Select(x => new CalendarFeedEntry(x.EventId, x.Title, x.Description, x.StartsAt, x.EndsAt,
            string.Join(", ", new[] { x.Location?.Name ?? x.LocationText, x.Location?.Address }.Where(part => !string.IsNullOrWhiteSpace(part))))));
    }

    /// <summary>Liefert nach Prüfung des geheimen Links nur aktuell für das Mitglied sichtbare Termine.</summary>
    [AllowAnonymous]
    [HttpGet("personal/{accountId:guid}/{token}/calendar.ics")]
    public async Task<IActionResult> Personal(Guid accountId, string token, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.MemberAccountId == accountId &&
            !x.IsBlocked && x.VerifiedAt != null && db.Members.Any(m => m.MemberId == x.MemberId && m.OrganizationId == x.OrganizationId && !m.IsDeleted), ct);
        if (account?.EncryptedCalendarToken is null || token.Length != 43) return NotFound();
        string expected;
        try { expected = protector.Unprotect(account.EncryptedCalendarToken); }
        catch (CryptographicException) { return NotFound(); }
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(token))) return NotFound();
        var visible = await events.GetMemberEventsAsync(accountId, ct);
        return Feed(visible.Where(x => x.CancelledAt == null).Select(x => new CalendarFeedEntry(x.EventId, x.Title, x.Description,
            x.StartsAt, x.EndsAt, string.Join(", ", new[] { x.LocationName, x.LocationAddress }.Where(part => !string.IsNullOrWhiteSpace(part))))));
    }

    /// <summary>Ermittelt das authentifizierte Mitgliedskonto für die Verwaltung des Links.</summary>
    private async Task<MemberAccount?> CurrentAccountAsync(CancellationToken ct) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? await db.MemberAccounts.SingleOrDefaultAsync(x => x.MemberAccountId == id, ct) : null;

    /// <summary>Liefert relative Pfade, damit kein ungeprüfter Hostname in Links übernommen wird.</summary>
    private IActionResult LinksResponse(MemberAccount account)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        string? token = null;
        if (account.EncryptedCalendarToken is not null)
            try { token = protector.Unprotect(account.EncryptedCalendarToken); } catch (CryptographicException) { }
        var prefix = Request.PathBase.Value ?? "";
        return Ok(new { publicPath = $"{prefix}/api/calendar-subscriptions/public/{account.OrganizationId}/calendar.ics",
            personalPath = token is null ? null : $"{prefix}/api/calendar-subscriptions/personal/{account.MemberAccountId}/{token}/calendar.ics" });
    }

    /// <summary>Gibt einen Kalender ohne speicherbare Antwort und ohne Dateidownload-Zwang zurück.</summary>
    private IActionResult Feed(IEnumerable<CalendarFeedEntry> entries)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(CalendarFile.BuildFeed(entries), "text/calendar; charset=utf-8");
    }
}
