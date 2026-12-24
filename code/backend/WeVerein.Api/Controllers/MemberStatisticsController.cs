using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt Statistikvorlagen, Auswertungen, CSV-Export und Löschungen für Mitgliederstatistiken bereit.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/member-statistics")]
public sealed class MemberStatisticsController(
    IMemberStatisticService service,
    WeVereinDbContext db) : ControllerBase
{
    /// <summary>Liefert alle Statistikvorlagen der eigenen Organisation.</summary>
    [HttpGet("templates")]
    public async Task<ActionResult<IReadOnlyList<MemberStatisticTemplateResponse>>> ListTemplates(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await service.ListTemplatesAsync(organizationId, cancellationToken));
    }

    /// <summary>Legt eine neue Statistikvorlage an.</summary>
    [HttpPost("templates")]
    public async Task<ActionResult<MemberStatisticTemplateResponse>> CreateTemplate(
        MemberStatisticTemplateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await CanWriteAsync(organizationId, actorId, cancellationToken)) return Forbid();
        try
        {
            var created = await service.CreateTemplateAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(ListTemplates), null, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Ändert eine bestehende Statistikvorlage.</summary>
    [HttpPatch("templates/{templateId:guid}")]
    public async Task<ActionResult<MemberStatisticTemplateResponse>> UpdateTemplate(
        Guid templateId, MemberStatisticTemplateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await CanWriteAsync(organizationId, actorId, cancellationToken)) return Forbid();
        try
        {
            var updated = await service.UpdateTemplateAsync(organizationId, actorId, templateId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Löscht eine bestätigte Statistikvorlage, ohne gespeicherte Auswertungen zu entfernen.</summary>
    [HttpDelete("templates/{templateId:guid}")]
    public async Task<IActionResult> DeleteTemplate(
        Guid templateId, MemberStatisticDeleteRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await CanWriteAsync(organizationId, actorId, cancellationToken)) return Forbid();
        if (!request.Confirmed)
        {
            ModelState.AddModelError(nameof(request.Confirmed), "Bitte bestätigen Sie das Löschen der Statistikvorlage.");
            return ValidationProblem(ModelState);
        }
        return await service.DeleteTemplateAsync(organizationId, actorId, templateId, cancellationToken)
            ? NoContent() : NotFound();
    }

    /// <summary>Liefert die für die Statistik auswählbaren Gruppen einschließlich inaktiver und gelöschter Gruppen.</summary>
    [HttpGet("groups")]
    public async Task<ActionResult<IReadOnlyList<MemberStatisticGroupOptionResponse>>> ListGroups(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await service.ListGroupsAsync(organizationId, cancellationToken));
    }

    /// <summary>Listet gespeicherte Statistikauswertungen der Organisation.</summary>
    [HttpGet("evaluations")]
    public async Task<ActionResult<IReadOnlyList<MemberStatisticEvaluationSummaryResponse>>> ListEvaluations(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await service.ListEvaluationsAsync(organizationId, cancellationToken));
    }

    /// <summary>Führt eine Statistikvorlage für Stichtag und Gruppenumfang aus.</summary>
    [HttpPost("templates/{templateId:guid}/evaluations")]
    public async Task<ActionResult<MemberStatisticEvaluationResponse>> Execute(
        Guid templateId, MemberStatisticEvaluationRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await CanWriteAsync(organizationId, actorId, cancellationToken)) return Forbid();
        try
        {
            var evaluation = await service.ExecuteAsync(organizationId, actorId, templateId, request, cancellationToken);
            return CreatedAtAction(nameof(GetEvaluation), new { evaluationId = evaluation.EvaluationId }, evaluation);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = exception.Message });
        }
    }

    /// <summary>Liefert eine gespeicherte Statistikauswertung.</summary>
    [HttpGet("evaluations/{evaluationId:guid}")]
    public async Task<ActionResult<MemberStatisticEvaluationResponse>> GetEvaluation(
        Guid evaluationId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var evaluation = await service.GetEvaluationAsync(organizationId, evaluationId, cancellationToken);
        return evaluation is null ? NotFound() : Ok(evaluation);
    }

    /// <summary>Löscht eine bestätigte gespeicherte Statistikauswertung.</summary>
    [HttpDelete("evaluations/{evaluationId:guid}")]
    public async Task<IActionResult> DeleteEvaluation(
        Guid evaluationId, MemberStatisticDeleteRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await CanWriteAsync(organizationId, actorId, cancellationToken)) return Forbid();
        if (!request.Confirmed)
        {
            ModelState.AddModelError(nameof(request.Confirmed), "Bitte bestätigen Sie das Löschen der Auswertung.");
            return ValidationProblem(ModelState);
        }
        return await service.DeleteEvaluationAsync(organizationId, actorId, evaluationId, cancellationToken)
            ? NoContent() : NotFound();
    }

    /// <summary>Lädt eine gespeicherte Auswertung als UTF-8-CSV-Datei herunter.</summary>
    [HttpGet("evaluations/{evaluationId:guid}/export")]
    public async Task<IActionResult> ExportCsv(Guid evaluationId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var file = await service.ExportCsvAsync(organizationId, evaluationId, cancellationToken);
        if (file is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, "text/csv; charset=utf-8", file.FileName);
    }

    /// <summary>Prüft das zusätzlich erforderliche Mitgliederschreibrecht der Sitzung.</summary>
    private async Task<bool> CanWriteAsync(Guid organizationId, Guid actorId, CancellationToken cancellationToken)
    {
        var permissions = await EffectivePermissions.GetAsync(db, organizationId, actorId, cancellationToken);
        return permissions.Contains("members.write");
    }
}
