using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet Aufnahmeformulare und nimmt öffentliche Einreichungen entgegen.</summary>
[ApiController]
[Route("api/admission-forms")]
public sealed class AdmissionFormsController(IAdmissionService admissionService) : ControllerBase
{
    /// <summary>Listet die Aufnahmeformulare der eigenen Organisation.</summary>
    [Authorize(Policy = "AdministrationRead")]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdmissionFormResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await admissionService.ListFormsAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert ein Aufnahmeformular der eigenen Organisation.</summary>
    [Authorize(Policy = "AdministrationRead")]
    [HttpGet("{formId:guid}")]
    public async Task<ActionResult<AdmissionFormResponse>> Get(Guid formId, CancellationToken cancellationToken)
    {
        if (!TryGetOrganization(out var organizationId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var result = await admissionService.GetFormAsync(organizationId, formId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Legt ein Aufnahmeformular an.</summary>
    [Authorize(Policy = "AdministrationWrite")]
    [HttpPost]
    public async Task<ActionResult<AdmissionFormResponse>> Create(
        AdmissionFormRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await admissionService.CreateFormAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { formId = result.AdmissionFormId }, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Ändert ein Aufnahmeformular.</summary>
    [Authorize(Policy = "AdministrationWrite")]
    [HttpPatch("{formId:guid}")]
    public async Task<ActionResult<AdmissionFormResponse>> Update(
        Guid formId, AdmissionFormRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await admissionService.UpdateFormAsync(organizationId, actorId, formId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Nimmt eine öffentliche Einreichung entgegen, ohne interne Daten Preis zu geben.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("PublicForms")]
    [HttpPost("{formId:guid}/submissions")]
    public async Task<ActionResult<AdmissionSubmissionResponse>> Submit(
        Guid formId, AdmissionSubmissionRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await admissionService.SubmitAsync(formId, request, cancellationToken);
            return result is null ? NotFound() : StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liest die Organisationskennung des angemeldeten Administrationskontos.</summary>
    private bool TryGetOrganization(out Guid organizationId) =>
        Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId) && organizationId != Guid.Empty;
}

/// <summary>Stellt veröffentlichte Aufnahmeformulare für den direkten Formularlink und die interne Formularseite bereit.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/admission-forms")]
public sealed class PublicAdmissionFormsController(IAdmissionService admissionService) : ControllerBase
{
    /// <summary>Liefert ein veröffentlichtes Formular ausschließlich mit öffentlichen Feldangaben.</summary>
    [HttpGet("{formId:guid}")]
    public async Task<ActionResult<PublicAdmissionFormResponse>> Get(Guid formId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await admissionService.GetPublicFormAsync(formId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}

/// <summary>Bearbeitet eingegangene Aufnahmeanträge der Mitgliederverwaltung.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/admission-requests")]
public sealed class AdmissionRequestsController(IAdmissionService admissionService) : ControllerBase
{
    /// <summary>Listet Aufnahmeanträge mit optionalem Statusfilter.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdmissionRequestResponse>>> List(
        [FromQuery] string? status, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId)) return Forbid();
        try { return Ok(await admissionService.ListRequestsAsync(organizationId, status, cancellationToken)); }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(status), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Nimmt einen offenen Aufnahmeantrag an und legt höchstens ein Mitgliederprofil an.</summary>
    [Authorize(Policy = "MembersWrite")]
    [HttpPost("{requestId:guid}/approve")]
    public async Task<ActionResult<AdmissionRequestResponse>> Approve(
        Guid requestId, [FromBody] AdmissionDecisionRequest? request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await admissionService.ApproveRequestAsync(
                organizationId, actorId, requestId, request ?? new AdmissionDecisionRequest(null, null), cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("decision", exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Lehnt einen offenen Aufnahmeantrag ab, ohne eine Mitgliedschaft anzulegen.</summary>
    [Authorize(Policy = "MembersWrite")]
    [HttpPost("{requestId:guid}/reject")]
    public async Task<ActionResult<AdmissionRequestResponse>> Reject(
        Guid requestId, [FromBody] AdmissionDecisionRequest? request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await admissionService.RejectRequestAsync(
                organizationId, actorId, requestId, request ?? new AdmissionDecisionRequest(null, null), cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("decision", exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }
}


