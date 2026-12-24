using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt Vorabprüfung und Download der BLSV-Bestandserhebung für die eigene Organisation bereit.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/members/export/blsv")]
public sealed class BlsvExportController(IBlsvExportService exportService) : ControllerBase
{
    /// <summary>Liefert Umfang, Abteilungen ohne Kennzeichen und Mitglieder mit fehlenden Angaben.</summary>
    [HttpGet]
    public async Task<ActionResult<BlsvExportPreviewResponse>> Preview(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await exportService.PreviewAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert die vollständige Meldung als Excel-Datei oder lehnt sie bei fehlenden Angaben ab.</summary>
    [HttpPost]
    public async Task<IActionResult> Export(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var file = await exportService.ExportAsync(organizationId, actorId, cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return File(file.Content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.FileName);
        }
        catch (BlsvExportBlockedException exception)
        {
            return Problem(
                title: "Bestandserhebung nicht möglich",
                detail: exception.Message,
                statusCode: StatusCodes.Status409Conflict);
        }
    }
}
