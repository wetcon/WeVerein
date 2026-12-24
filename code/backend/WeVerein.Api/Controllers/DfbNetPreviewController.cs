using System.Text;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualBasic.FileIO;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt geschützte Vorschau, Übernahme und Nachbearbeitung von DFBNet-Importen bereit.</summary>
[ApiController]
[Route("api/imports/dfbnet")]
[Authorize(Policy = "MembersRead")]
[Authorize(Policy = "MembersWrite")]
[Authorize(Policy = "AdministrationRead")]
[Authorize(Policy = "FinanceRead")]
[Authorize(Policy = "FinanceWrite")]
public sealed class DfbNetPreviewController(IDfbNetImportService import, IDfbNetDraftService drafts,
    IAuthorizationService authorization) : ControllerBase
{
    private const long MaximumFileBytes = 5 * 1024 * 1024;

    /// <summary>Prüft eine UTF-8-CSV-Datei und liefert Vorschläge ohne Übernahme.</summary>
    [HttpPost("preview")]
    [RequestSizeLimit(MaximumFileBytes + 65536)]
    [ProducesResponseType<DfbNetPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DfbNetPreviewResponse>> Preview([FromForm] IFormFile file, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (file.Length == 0 || file.Length > MaximumFileBytes)
        {
            ModelState.AddModelError(nameof(file), "Die Datei muss zwischen 1 Byte und 5 MiB groß sein.");
            return ValidationProblem(ModelState);
        }
        try
        {
            await using var stream = new MemoryStream();
            await file.CopyToAsync(stream, cancellationToken);
            var result = await import.PreviewAsync(organizationId, actorId, stream.ToArray(), cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return Ok(result);
        }
        catch (MalformedLineException)
        {
            ModelState.AddModelError(nameof(file), "Die CSV-Datei enthält fehlerhafte Anführungszeichen.");
        }
        catch (DecoderFallbackException)
        {
            ModelState.AddModelError(nameof(file), "Die CSV-Datei muss UTF-8-kodiert sein.");
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(file), exception.Message);
        }
        catch (DfbNetImportConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        return ValidationProblem(ModelState);
    }

    /// <summary>Übernimmt ausdrücklich bestätigte Mitglieder und Beitragszuordnungen aus einer unveränderten Vorschau.</summary>
    [HttpPost("import")]
    [RequestSizeLimit(MaximumFileBytes + 4 * 1024 * 1024)]
    [ProducesResponseType<DfbNetImportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DfbNetImportResponse>> Import([FromForm] IFormFile file, [FromForm] string decisions, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (file.Length == 0 || file.Length > MaximumFileBytes)
        {
            ModelState.AddModelError(nameof(file), "Die Datei muss zwischen 1 Byte und 5 MiB groß sein.");
            return ValidationProblem(ModelState);
        }
        try
        {
            var request = JsonSerializer.Deserialize<DfbNetImportRequest>(decisions, JsonSerializerOptions.Web)
                ?? throw new ArgumentException("Die bestätigten Entscheidungen fehlen.");
            if (request.Members?.Any(item => item?.RestoreMember == true) == true &&
                !(await authorization.AuthorizeAsync(User, "AdministrationWrite")).Succeeded)
                return Forbid();
            await using var stream = new MemoryStream();
            await file.CopyToAsync(stream, cancellationToken);
            var result = await import.ImportAsync(organizationId, actorId, stream.ToArray(), request, cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return Ok(result);
        }
        catch (JsonException)
        {
            ModelState.AddModelError(nameof(decisions), "Die bestätigten Entscheidungen sind ungültig.");
        }
        catch (MalformedLineException)
        {
            ModelState.AddModelError(nameof(file), "Die CSV-Datei enthält fehlerhafte Anführungszeichen.");
        }
        catch (DecoderFallbackException)
        {
            ModelState.AddModelError(nameof(file), "Die CSV-Datei muss UTF-8-kodiert sein.");
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(decisions), exception.Message);
        }
        catch (DfbNetImportConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        catch (ContributionPayerConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        return ValidationProblem(ModelState);
    }

    /// <summary>Liefert die Entwurfsübersicht des eigenen Vereins.</summary>
    [HttpGet("drafts")]
    [ProducesResponseType<IReadOnlyList<DfbNetDraftSummary>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DfbNetDraftSummary>>> ListDrafts(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await drafts.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert Quellfelder und Version eines geschützten Importentwurfs.</summary>
    [HttpGet("drafts/{draftId:guid}")]
    [ProducesResponseType<DfbNetDraftResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DfbNetDraftResponse>> GetDraft(Guid draftId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var result = await drafts.GetAsync(organizationId, draftId, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Speichert überarbeitete Quellfelder, ohne einen veralteten Entwurf zu überschreiben.</summary>
    [HttpPut("drafts/{draftId:guid}")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType<DfbNetDraftResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DfbNetDraftResponse>> UpdateDraft(Guid draftId, UpdateDfbNetDraftRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await drafts.UpdateAsync(organizationId, actorId, draftId, request, cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (DfbNetImportConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }

    /// <summary>Löscht nach ausdrücklicher Bestätigung einen unveränderten Importentwurf.</summary>
    [HttpDelete("drafts/{draftId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDraft(Guid draftId, DeleteDfbNetDraftRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await drafts.DeleteAsync(organizationId, actorId, draftId, request.Version, cancellationToken) ? NoContent() : NotFound();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (DfbNetImportConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }
}
