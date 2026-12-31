using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeVerein.Api.Contracts;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt den eigenen Mitgliedsausweis für die Mitgliedersitzung bereit.</summary>
[ApiController]
[Authorize(Policy = "MemberPortal")]
[Route("api/member-access/membership-card")]
public sealed class MemberMembershipCardController(MembershipCardService cards) : ControllerBase
{
    /// <summary>Liefert den Mitgliedsausweis des über die Mitgliedersitzung verknüpften Mitglieds.</summary>
    [HttpGet]
    public async Task<ActionResult<MemberCardResponse>> Get(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        var card = await cards.GetOwnCardAsync(accountId, cancellationToken);
        return card is null ? Unauthorized() : Ok(card);
    }
}

/// <summary>Ermöglicht die öffentliche Prüfung eines Mitgliedsausweises über seinen QR-Code ohne Anmeldung.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/membership-cards")]
public sealed class PublicMembershipCardController(MembershipCardService cards) : ControllerBase
{
    /// <summary>Prüft den Ausweis-Token und liefert den aktuellen Mitgliedsstatus ohne Finanz- oder Kontaktdaten.</summary>
    [HttpGet("{token}")]
    [EnableRateLimiting("MembershipCard")]
    public async Task<ActionResult<MembershipCardVerificationResponse>> Verify(string token, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var result = await cards.VerifyAsync(token, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}
