using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt Import, Abgleich und manuelle Zuordnung der BLSV-Zuordnungsliste bereit.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/associations/blsv")]
public sealed class BlsvDivisionController(
    IBlsvDivisionAssignmentService service,
    WeVereinDbContext db) : ControllerBase
{
    /// <summary>Liefert den aktuellen Import, die Einträge und den Zuordnungsreport.</summary>
    [HttpGet("assignment")]
    public async Task<ActionResult<BlsvAssignmentResponse>> GetAssignment(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await HasPermissionsAsync(organizationId, actorId, requireWrite: false, cancellationToken)) return Forbid();
        return Ok(await service.GetAssignmentAsync(organizationId, cancellationToken));
    }

    /// <summary>Importiert eine CSV-Datei der BLSV-Zuordnungsliste und führt den Abgleich aus.</summary>
    [HttpPost("division-list/import")]
    public async Task<ActionResult<BlsvAssignmentResponse>> Import(
        [FromForm] IFormFile? file, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await HasPermissionsAsync(organizationId, actorId, requireWrite: true, cancellationToken)) return Forbid();
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError(nameof(file), "Bitte wählen Sie eine CSV-Datei aus.");
            return ValidationProblem(ModelState);
        }
        try
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream, cancellationToken);
            return Ok(await service.ImportAsync(
                organizationId, actorId, file.FileName, stream.ToArray(), cancellationToken));
        }
        catch (BlsvDivisionImportException exception)
        {
            return Problem(
                title: "BLSV-Zuordnungsliste ungültig",
                detail: exception.Message,
                statusCode: StatusCodes.Status400BadRequest);
        }
    }

    /// <summary>Ordnet eine offene Gruppe manuell einem Eintrag der aktuellen BLSV-Liste zu.</summary>
    [HttpPatch("groups/{groupId:guid}/sport-division")]
    public async Task<ActionResult<BlsvAssignmentResponse>> AssignManual(
        Guid groupId, BlsvManualAssignmentRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await HasPermissionsAsync(organizationId, actorId, requireWrite: true, cancellationToken)) return Forbid();
        if (request.DivisionEntryId == Guid.Empty)
        {
            ModelState.AddModelError(nameof(request.DivisionEntryId), "Bitte wählen Sie einen Eintrag der BLSV-Liste aus.");
            return ValidationProblem(ModelState);
        }
        try
        {
            return Ok(await service.AssignManualAsync(
                organizationId, actorId, groupId, request.DivisionEntryId, cancellationToken));
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Prüft die zusätzlich erforderlichen Administrationsrechte der Sitzung.</summary>
    private async Task<bool> HasPermissionsAsync(
        Guid organizationId, Guid actorId, bool requireWrite, CancellationToken cancellationToken)
    {
        var permissions = await EffectivePermissions.GetAsync(db, organizationId, actorId, cancellationToken);
        return permissions.Contains("administration.read") &&
               (!requireWrite || permissions.Contains("administration.write"));
    }
}
