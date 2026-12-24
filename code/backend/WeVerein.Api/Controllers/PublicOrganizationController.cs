using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt Vereinsname und Vereinslogo für die Anmeldeseiten ohne Sitzung bereit.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/organization")]
public sealed class PublicOrganizationController(
    WeVereinDbContext db, AdministrationService administration) : ControllerBase
{
    /// <summary>Liefert die Vereinskennung oder 204, wenn die Installation keinem einzelnen Verein zugeordnet ist.</summary>
    [HttpGet]
    public async Task<ActionResult<PublicOrganizationResponse>> Get(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (await GetSingleOrganizationIdAsync(cancellationToken) is not { } organizationId) return NoContent();
        return Ok(await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => new PublicOrganizationResponse(
                item.Name, db.OrganizationLogos.Any(logo => logo.OrganizationId == organizationId)))
            .SingleAsync(cancellationToken));
    }

    /// <summary>Liefert das Vereinslogo derselben eindeutig zugeordneten Organisation.</summary>
    [HttpGet("logo")]
    public async Task<IActionResult> Logo(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (await GetSingleOrganizationIdAsync(cancellationToken) is not { } organizationId) return NotFound();
        var logo = await administration.GetOrganizationLogoAsync(organizationId, cancellationToken);
        return logo is null ? NotFound() : File(logo.ImageData, logo.ContentType);
    }

    /// <summary>Ermittelt den Verein nur bei genau einem Eintrag, damit fremde Vereinsnamen nicht öffentlich werden.</summary>
    private async Task<Guid?> GetSingleOrganizationIdAsync(CancellationToken cancellationToken)
    {
        var ids = await db.Organizations.AsNoTracking().OrderBy(item => item.OrganizationId)
            .Select(item => item.OrganizationId).Take(2).ToListAsync(cancellationToken);
        return ids.Count == 1 ? ids[0] : null;
    }
}

/// <summary>Enthält ausschließlich die vor der Anmeldung sichtbare Vereinskennung.</summary>
public sealed record PublicOrganizationResponse(string Name, bool HasLogo);
