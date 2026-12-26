using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt die organisationsgebundene Herbert-Konfiguration mit Wissensquellen und Indexierungsaktionen bereit.</summary>
[ApiController]
[Authorize]
[Route("api/organization/ollama-settings")]
public sealed class OrganizationOllamaSettingsController(
    IOllamaSettingsService settings,
    IAssistantKnowledgeService knowledge) : ControllerBase
{
    /// <summary>Liefert die Herbert-Einstellungen samt Wissensquellen und Indexierungsstatus.</summary>
    [HttpGet]
    [Authorize(Policy = "AdministrationRead")]
    public async Task<ActionResult<OllamaSettingsResponse>> Get(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        return Ok(await settings.GetAsync(organizationId, cancellationToken));
    }

    /// <summary>Prüft und speichert Einstellungen und Wissensquellen der Organisation.</summary>
    [HttpPut]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<OllamaSettingsResponse>> Update(
        OllamaSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return Ok(await settings.UpdateAsync(organizationId, actorId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(exception.ParamName ?? nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Prüft die übergebene Verbindung zu Ollama samt Modell und Embedding-Modell.</summary>
    [HttpPost("test")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<OllamaConnectionTestResponse>> Test(
        OllamaConnectionTestRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out _)) return Forbid();
        return Ok(await settings.TestAsync(request, cancellationToken));
    }

    /// <summary>Indexiert die freigegebenen öffentlichen Wissensquellen neu.</summary>
    [HttpPost("refresh")]
    [Authorize(Policy = "AdministrationWrite")]
    public async Task<ActionResult<OllamaIndexRefreshResponse>> Refresh(
        [FromQuery] Guid? sourceId, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        try
        {
            return Ok(await knowledge.RefreshAsync(organizationId, sourceId, cancellationToken));
        }
        catch (InvalidOperationException exception)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: exception.Message);
        }
    }

    /// <summary>Liest die Organisationskennung aus dem Administrationskonto.</summary>
    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) && organizationId != Guid.Empty;
}

/// <summary>Stellt den Mitgliedern den Chat mit Herbert sowie seinen Verfügbarkeitsstatus bereit.</summary>
[ApiController]
[Authorize(Policy = "MemberPortal")]
[Route("api/member-access/assistant")]
public sealed class MemberAssistantController(IMemberAssistantService assistant) : ControllerBase
{
    /// <summary>Meldet, ob Herbert für die aktuelle Mitgliedersitzung angezeigt werden soll.</summary>
    [HttpGet("status")]
    public async Task<ActionResult<AssistantStatusResponse>> Status(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(new AssistantStatusResponse(await assistant.IsAvailableAsync(accountId, cancellationToken)));
    }

    /// <summary>Beantwortet eine Frage ohne dauerhafte Speicherung des Gesprächs.</summary>
    [HttpPost("chat")]
    public async Task<ActionResult<AssistantChatResponse>> Chat(
        AssistantChatRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return Ok(await assistant.AskAsync(accountId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (OllamaUnavailableException exception)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: exception.Message);
        }
    }

    /// <summary>Liest die Mitgliedskontokennung aus der persönlichen Sitzung.</summary>
    private bool TryGetAccountId(out Guid accountId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out accountId) && accountId != Guid.Empty;
}

/// <summary>Übersetzt Fragen der Mitgliederverwaltung in Filtervorschläge der Mitgliederliste.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/members/filter-suggestion")]
public sealed class MemberFilterSuggestionController(
    IMemberFilterSuggestionService suggestions,
    IOllamaSettingsService settings) : ControllerBase
{
    /// <summary>Meldet, ob die Ollama-Anbindung für die Mitgliederfilterung aktiviert ist.</summary>
    [HttpGet("status")]
    public async Task<ActionResult<AssistantStatusResponse>> Status(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(new AssistantStatusResponse(await settings.IsEnabledAsync(organizationId, cancellationToken)));
    }

    /// <summary>Validiert den Prompt und liefert die vom Modell erkannten Filter samt Zusammenfassung.</summary>
    [HttpPost]
    public async Task<ActionResult<MemberFilterSuggestionResponse>> Suggest(
        MemberFilterSuggestionRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var question = request.Question?.Trim() ?? "";
        if (question.Length == 0)
        {
            ModelState.AddModelError(nameof(request.Question), "Bitte geben Sie eine Frage ein.");
            return ValidationProblem(ModelState);
        }
        if (question.Length > 500)
        {
            ModelState.AddModelError(nameof(request.Question), "Die Frage darf höchstens 500 Zeichen enthalten.");
            return ValidationProblem(ModelState);
        }
        try
        {
            return Ok(await suggestions.SuggestAsync(organizationId, question, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request.Question), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (OllamaUnavailableException exception)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: exception.Message);
        }
    }

    /// <summary>Liest die Organisationskennung aus dem Administrationskonto.</summary>
    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) && organizationId != Guid.Empty;
}
