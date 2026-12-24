using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt das Vereinslogo der aktuellen Administrationssitzung bereit.</summary>
[ApiController]
[Route("api/organization/logo")]
[Authorize]
public sealed class OrganizationLogoController(AdministrationService administration) : ControllerBase
{
    private const long MaximumRequestSizeBytes = OrganizationLogoImageValidator.MaximumSizeBytes + 64 * 1024;

    /// <summary>Gibt das Logo der aktuellen Organisation als Bilddatei zurück.</summary>
    [HttpGet]
    [Produces("image/png", "image/jpeg", "image/webp")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        var logo = await administration.GetOrganizationLogoAsync(organizationId, cancellationToken);
        return logo is null ? NoContent() : File(logo.ImageData, logo.ContentType);
    }

    /// <summary>Fügt ein gültiges Vereinslogo hinzu oder ersetzt das bisherige Bild.</summary>
    [HttpPut]
    [Authorize(Policy = "AdministrationWrite")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaximumRequestSizeBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumRequestSizeBytes)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Put(
        [FromForm(Name = "logo")] IFormFile? logo,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (logo is null || logo.Length == 0)
        {
            ModelState.AddModelError("logo", "Wählen Sie eine Bilddatei für das Vereinslogo aus.");
            return ValidationProblem(ModelState);
        }

        if (logo.Length > OrganizationLogoImageValidator.MaximumSizeBytes)
        {
            return Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Das Vereinslogo darf höchstens 2 MiB groß sein.");
        }

        await using var stream = new MemoryStream((int)logo.Length);
        await logo.CopyToAsync(stream, cancellationToken);
        var imageData = stream.ToArray();
        if (!OrganizationLogoImageValidator.TryValidate(
                imageData, out var contentType, out var error, out var tooLarge))
        {
            if (tooLarge)
            {
                return Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: error);
            }

            ModelState.AddModelError("logo", error ?? "Das Vereinslogo ist ungültig.");
            return ValidationProblem(ModelState);
        }

        var saved = await administration.SaveOrganizationLogoAsync(
            organizationId, actorId, contentType!, imageData, cancellationToken);
        return saved ? NoContent() : NotFound();
    }

    /// <summary>Entfernt das Vereinslogo der aktuellen Organisation.</summary>
    [HttpDelete]
    [Authorize(Policy = "AdministrationWrite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        var removed = await administration.RemoveOrganizationLogoAsync(
            organizationId, actorId, cancellationToken);
        return removed ? NoContent() : NotFound();
    }

    /// <summary>Liest die Organisations- und Akteurs-ID aus den geprüften Sitzungsansprüchen.</summary>
    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}
