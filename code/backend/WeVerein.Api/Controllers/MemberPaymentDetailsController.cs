using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt geschützte Finanzdaten und historische Quelldaten von Mitgliedern bereit.</summary>
[ApiController]
[Route("api/members/{memberId:guid}/payment-details")]
[Authorize(Policy = "MembersRead")]
[Authorize(Policy = "MembersWrite")]
[Authorize(Policy = "AdministrationRead")]
[Authorize(Policy = "FinanceRead")]
[Authorize(Policy = "FinanceWrite")]
public sealed class MemberPaymentDetailsController(IDfbNetPaymentDetailsService paymentDetails) : ControllerBase
{
    private const long MaximumDocumentRequestBytes = MandateDocumentValidator.MaximumSizeBytes + 64 * 1024;

    /// <summary>Liefert das gespeicherte Mandatsformular zur geschützten Anzeige im Browser.</summary>
    [HttpGet("mandates/{id:guid}/document")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMandateDocument(Guid memberId, Guid id, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var document = await paymentDetails.GetMandateDocumentAsync(organizationId, memberId, id, cancellationToken);
        if (document is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Disposition"] = $"inline; filename*=UTF-8''{Uri.EscapeDataString(document.FileName)}";
        return File(document.Data, document.ContentType);
    }

    /// <summary>Speichert oder ersetzt ein Mandatsformular als PDF- oder Bilddatei.</summary>
    [HttpPut("mandates/{id:guid}/document")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaximumDocumentRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumDocumentRequestBytes)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> PutMandateDocument(Guid memberId, Guid id,
        [FromForm(Name = "document")] IFormFile? document, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (document is null || document.Length == 0)
        {
            ModelState.AddModelError("document", "Wählen Sie eine Datei für das Mandatsformular aus.");
            return ValidationProblem(ModelState);
        }
        if (document.Length > MandateDocumentValidator.MaximumSizeBytes)
            return Problem(statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Das Mandatsformular darf höchstens 10 MiB groß sein.");
        await using var stream = new MemoryStream((int)document.Length);
        await document.CopyToAsync(stream, cancellationToken);
        var data = stream.ToArray();
        if (!MandateDocumentValidator.TryValidate(data, out var contentType, out var error, out var tooLarge))
        {
            if (tooLarge) return Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: error);
            ModelState.AddModelError("document", error ?? "Die Datei ist kein gültiges Mandatsformular.");
            return ValidationProblem(ModelState);
        }
        var fileName = Path.GetFileName(document.FileName).Trim();
        if (fileName.Length > 255) fileName = fileName[^255..];
        if (string.IsNullOrWhiteSpace(fileName)) fileName = contentType == "application/pdf" ? "mandatsformular.pdf" : "mandatsformular";
        var saved = await paymentDetails.SaveMandateDocumentAsync(
            organizationId, actorId, memberId, id, fileName, contentType!, data, cancellationToken);
        return saved ? NoContent() : NotFound();
    }

    /// <summary>Liefert Bankdaten, Mandate und Quellhistorie des eigenen Vereinsmitglieds.</summary>
    [HttpGet]
    [ProducesResponseType<DfbNetPaymentDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DfbNetPaymentDetailsResponse>> PaymentDetails(Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var result = await paymentDetails.GetAsync(organizationId, memberId, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Korrigiert oder löscht eine einzeln bestätigte Finanzangabe in der angezeigten Version.</summary>
    [HttpPatch("{kind}/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CorrectPaymentDetails(Guid memberId, string kind, Guid id,
        DfbNetPaymentCorrectionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return await paymentDetails.CorrectAsync(organizationId, actorId, memberId, kind, id, request, cancellationToken)
                ? NoContent() : NotFound();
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
