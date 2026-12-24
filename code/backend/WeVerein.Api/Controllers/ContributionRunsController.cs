using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt prüfbare Beitragsläufe mit Vorabinformation und SEPA-Lastschriftdatei bereit.</summary>
[ApiController]
[Authorize(Policy = "FinanceRead")]
[Route("api/contribution-runs")]
public sealed class ContributionRunsController(IContributionRunService runs) : ControllerBase
{
    /// <summary>Liefert die auswählbaren Abteilungen und den Hauptverein für Beitragsläufe.</summary>
    [HttpGet("groups")]
    public async Task<ActionResult<IReadOnlyList<ContributionRunGroupResponse>>> ListGroups(
        CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await runs.ListGroupsAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert die Beitragsläufe der Organisation, optional für ein Kalenderjahr.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ContributionRunSummaryResponse>>> List(
        [FromQuery] int? year, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await runs.ListAsync(organizationId, year, cancellationToken));
    }

    /// <summary>Liefert einen Beitragslauf mit Vorschau, Hinweisen und erzeugter Datei.</summary>
    [HttpGet("{runId:guid}")]
    public async Task<ActionResult<ContributionRunResponse>> Get(Guid runId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var result = await runs.GetAsync(organizationId, runId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Bereitet einen Beitragslauf für ein Kalenderjahr vor.</summary>
    [HttpPost]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<ContributionRunResponse>> Create(
        CreateContributionRunRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteAsync<ContributionRunResponse>(async () =>
        {
            var result = await runs.CreateAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { runId = result.ContributionRunId }, result);
        });
    }

    /// <summary>Ändert Zusammenfassung, Einzugsdatum oder Vorabfrist eines vorbereiteten Laufs.</summary>
    [HttpPatch("{runId:guid}")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<ContributionRunResponse>> Update(
        Guid runId, UpdateContributionRunRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteAsync<ContributionRunResponse>(async () =>
        {
            var result = await runs.UpdateAsync(organizationId, actorId, runId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        });
    }

    /// <summary>Löscht einen vorbereiteten Beitragslauf; exportierte oder bestätigte Läufe bleiben erhalten.</summary>
    [HttpDelete("{runId:guid}")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<IActionResult> Delete(Guid runId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteActionAsync(async () =>
            await runs.DeleteAsync(organizationId, actorId, runId, cancellationToken)
                ? NoContent() : NotFound());
    }

    /// <summary>Versendet die Vorabinformation für alle Zahlenden des Beitragslaufs.</summary>
    [HttpPost("{runId:guid}/pre-notifications")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<ContributionRunResponse>> SendPreNotifications(
        Guid runId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteAsync<ContributionRunResponse>(async () =>
        {
            var result = await runs.SendPreNotificationsAsync(organizationId, actorId, runId, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        });
    }

    /// <summary>Erzeugt nach Bestätigung die SEPA-XML-Lastschriftdatei.</summary>
    [HttpPost("{runId:guid}/export")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<ContributionRunResponse>> Export(
        Guid runId, ExportContributionRunRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteAsync<ContributionRunResponse>(async () =>
        {
            var result = await runs.ExportAsync(organizationId, actorId, runId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        });
    }

    /// <summary>Bestätigt den erfolgreichen Einzug eines exportierten Laufs.</summary>
    [HttpPost("{runId:guid}/collection-confirmed")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<ContributionRunResponse>> ConfirmCollection(
        Guid runId, ConfirmContributionRunCollectionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteAsync<ContributionRunResponse>(async () =>
        {
            var result = await runs.ConfirmCollectionAsync(organizationId, actorId, runId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        });
    }

    /// <summary>Erfasst eine Rückgabe und öffnet die betroffene Forderung erneut nur mit Freigabepflicht.</summary>
    [HttpPost("{runId:guid}/claims/{claimId:guid}/return")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<ActionResult<ContributionRunResponse>> ReturnClaim(
        Guid runId, Guid claimId, ReturnContributionClaimRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteAsync<ContributionRunResponse>(async () =>
        {
            var result = await runs.ReturnClaimAsync(
                organizationId, actorId, runId, claimId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        });
    }

    /// <summary>Gibt einen fehlgeschlagenen Einzug nach Prüfung ausdrücklich für einen erneuten Lauf frei.</summary>
    [HttpPost("/api/contribution-claims/{claimId:guid}/approve-retry")]
    [Authorize(Policy = "FinanceWrite")]
    public async Task<IActionResult> ApproveRetry(Guid claimId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await ExecuteActionAsync(async () =>
            await runs.ApproveRetryAsync(organizationId, actorId, claimId, cancellationToken)
                ? NoContent() : NotFound());
    }

    /// <summary>Führt eine Beitragslauf-Aktion aus und übersetzt erwartete Fachfehler in HTTP-Antworten.</summary>
    private async Task<ActionResult<T>> ExecuteAsync<T>(Func<Task<ActionResult<T>>> action)
    {
        try
        {
            return await action();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("request", exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }

    /// <summary>Führt eine Aktion ohne Rückgabedaten aus und übersetzt erwartete Fachfehler in HTTP-Antworten.</summary>
    private async Task<IActionResult> ExecuteActionAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("request", exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }
}
