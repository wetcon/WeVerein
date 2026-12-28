using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "MeetingsRead")]
[Route("api/meetings")]
public sealed class MeetingsController(IMeetingService meetingService) : ControllerBase
{
    private const long MaximumAttachmentRequestBytes = MeetingAttachmentValidator.MaximumSizeBytes + 64 * 1024;

    /// <summary>Lists meetings within the administrator's organization.</summary>
    [HttpGet]
    [ProducesResponseType<MeetingListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MeetingListResponse>> GetMeetings(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
        {
            ModelState.AddModelError(nameof(page), "Page must be positive and PageSize must be between 1 and 100.");
            return ValidationProblem(ModelState);
        }
        return Ok(await meetingService.GetMeetingsAsync(organizationId, page, pageSize, cancellationToken));
    }

    /// <summary>Gets a meeting and its draft agenda.</summary>
    [HttpGet("{meetingId:guid}")]
    [ProducesResponseType<MeetingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeetingResponse>> GetMeeting(Guid meetingId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        var meeting = await meetingService.GetMeetingAsync(organizationId, meetingId, cancellationToken);
        return meeting is null ? NotFound() : Ok(meeting);
    }

    /// <summary>Creates a draft meeting and its associated event.</summary>
    [HttpPost]
    [Authorize(Policy = "MeetingsWrite")]
    [ProducesResponseType<MeetingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MeetingResponse>> CreateMeeting(
        CreateMeetingRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200)
            ModelState.AddModelError(nameof(request.Title), "A title of at most 200 characters is required.");
        if (request.StartsAt is null)
            ModelState.AddModelError(nameof(request.StartsAt), "A start time is required.");
        if (request.EndsAt is null)
            ModelState.AddModelError(nameof(request.EndsAt), "An end time is required.");
        else if (request.StartsAt is { } start && request.EndsAt < start)
            ModelState.AddModelError(nameof(request.EndsAt), "The end time cannot be earlier than the start time.");
        if (request.Visibility is not null && request.Visibility is not ("Public" or "Internal" or "Group"))
            ModelState.AddModelError(nameof(request.Visibility), "Visibility must be Public, Internal or Group.");
        if (request.Capacity is <= 0)
            ModelState.AddModelError(nameof(request.Capacity), "Capacity must be positive.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var meeting = await meetingService.CreateMeetingAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(GetMeeting), new { meetingId = meeting.MeetingId }, meeting);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Partially updates a meeting's metadata.</summary>
    [HttpPatch("{meetingId:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    [ProducesResponseType<MeetingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeetingResponse>> UpdateMeeting(
        Guid meetingId, UpdateMeetingRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (request.Status is not null && request.Status is not ("Draft" or "Published" or "Archived"))
            ModelState.AddModelError(nameof(request.Status), "Status must be Draft, Published, or Archived.");
        if (request.Minutes?.Length > 20000)
            ModelState.AddModelError(nameof(request.Minutes), "Minutes cannot exceed 20000 characters.");
        if (request.Visibility is not null && request.Visibility is not ("Public" or "Internal" or "Group"))
            ModelState.AddModelError(nameof(request.Visibility), "Visibility must be Public, Internal or Group.");
        if (request.Capacity is <= 0)
            ModelState.AddModelError(nameof(request.Capacity), "Capacity must be positive.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var meeting = await meetingService.UpdateMeetingAsync(organizationId, actorId, meetingId, request, cancellationToken);
            return meeting is null ? NotFound() : Ok(meeting);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Deletes an unpublished draft meeting after explicit confirmation.</summary>
    [HttpDelete("{meetingId:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteMeeting(
        Guid meetingId, [FromQuery] bool confirmed, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await meetingService.DeleteMeetingAsync(organizationId, actorId, meetingId, confirmed, cancellationToken)
                ? NoContent()
                : NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            return Conflict();
        }
    }

    /// <summary>Replaces a draft agenda with a complete ordered list.</summary>
    [HttpPut("{meetingId:guid}/agenda")]
    [Authorize(Policy = "MeetingsWrite")]
    [ProducesResponseType<MeetingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeetingResponse>> UpdateAgenda(
        Guid meetingId, UpdateMeetingAgendaRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        IReadOnlyList<MeetingAgendaEntryRequest> entries;
        if (request.Entries is not null)
        {
            entries = request.Entries.Where(entry => entry is not null)
                .Select(entry => new MeetingAgendaEntryRequest { AgendaItemId = entry!.AgendaItemId, Title = entry.Title }).ToArray();
            if (request.Entries.Any(entry => entry is null) || entries.Count > 100 ||
                entries.Any(entry => string.IsNullOrWhiteSpace(entry.Title) || entry.Title.Trim().Length > 500))
            {
                ModelState.AddModelError(nameof(request.Entries), "Provide up to 100 nonempty agenda items of at most 500 characters.");
                return ValidationProblem(ModelState);
            }
        }
        else if (request.Items is not null && request.Items.Count <= 100 &&
                 request.Items.All(item => !string.IsNullOrWhiteSpace(item) && item.Trim().Length <= 500))
        {
            entries = request.Items.Select(item => new MeetingAgendaEntryRequest { Title = item!.Trim() }).ToArray();
        }
        else
        {
            ModelState.AddModelError(nameof(request.Items), "Provide up to 100 nonempty agenda items of at most 500 characters.");
            return ValidationProblem(ModelState);
        }
        try
        {
            var meeting = await meetingService.UpdateAgendaAsync(organizationId, actorId, meetingId, entries, cancellationToken);
            return meeting is null ? NotFound() : Ok(meeting);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Speichert zusammenfassend das Protokoll einschließlich TOP-Texten und Beschlüssen.</summary>
    [HttpPut("{meetingId:guid}/minutes")]
    [Authorize(Policy = "MeetingsWrite")]
    [ProducesResponseType<MeetingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeetingResponse>> UpdateMinutes(
        Guid meetingId, UpdateMeetingMinutesRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (request.Minutes?.Length > 20000)
            ModelState.AddModelError(nameof(request.Minutes), "Minutes cannot exceed 20000 characters.");
        if (request.Items is null)
            ModelState.AddModelError(nameof(request.Items), "Items are required.");
        else
        {
            for (var index = 0; index < request.Items.Count; index++)
            {
                var item = request.Items[index];
                if (item is null) ModelState.AddModelError($"items[{index}]", "Ein Tagesordnungspunkt ist erforderlich.");
                else if (item.Minutes?.Length > 20000)
                    ModelState.AddModelError($"items[{index}].minutes", "Der Protokolltext eines Tagesordnungspunkts darf höchstens 20000 Zeichen lang sein.");
            }
        }
        if (request.Resolutions is null)
            ModelState.AddModelError(nameof(request.Resolutions), "Resolutions are required.");
        else
        {
            for (var index = 0; index < request.Resolutions.Count; index++)
            {
                var resolution = request.Resolutions[index];
                if (resolution is null)
                {
                    ModelState.AddModelError($"resolutions[{index}]", "Ein Beschluss ist erforderlich.");
                    continue;
                }
                if (resolution.Remove) continue;
                if (string.IsNullOrWhiteSpace(resolution.Text) || resolution.Text.Trim().Length > 5000)
                    ModelState.AddModelError($"resolutions[{index}].text", "Bitte geben Sie einen Beschlusstext mit höchstens 5000 Zeichen ein.");
                if (string.IsNullOrWhiteSpace(resolution.Result) || resolution.Result.Trim().Length > 200)
                    ModelState.AddModelError($"resolutions[{index}].result", "Bitte geben Sie ein Ergebnis mit höchstens 200 Zeichen ein.");
            }
        }
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var meeting = await meetingService.UpdateMinutesAsync(organizationId, actorId, meetingId, request, cancellationToken);
            return meeting is null ? NotFound() : Ok(meeting);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Updates the meeting minutes through the legacy resolutions endpoint.</summary>
    [HttpPut("{meetingId:guid}/resolutions")]
    [Authorize(Policy = "MeetingsWrite")]
    [ProducesResponseType<MeetingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeetingResponse>> UpdateResolutions(
        Guid meetingId, UpdateMeetingResolutionsRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (request.Minutes is not null && request.Minutes.Length > 20000)
        {
            ModelState.AddModelError(nameof(request.Minutes), "Minutes cannot exceed 20000 characters.");
            return ValidationProblem(ModelState);
        }
        var meeting = await meetingService.UpdateMeetingAsync(organizationId, actorId, meetingId,
            new UpdateMeetingRequest { Minutes = request.Minutes }, cancellationToken);
        return meeting is null ? NotFound() : Ok(meeting);
    }

    /// <summary>Lists all resolutions of a meeting.</summary>
    [HttpGet("{meetingId:guid}/resolutions")]
    public async Task<ActionResult<IReadOnlyList<ResolutionResponse>>> GetResolutions(
        Guid meetingId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        var resolutions = await meetingService.GetResolutionsAsync(organizationId, meetingId, cancellationToken);
        return resolutions is null ? NotFound() : Ok(resolutions);
    }

    /// <summary>Creates a resolution assigned to a meeting.</summary>
    [HttpPost("{meetingId:guid}/resolutions")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<ResolutionResponse>> CreateResolution(
        Guid meetingId, ResolutionRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Trim().Length > 5000)
            ModelState.AddModelError(nameof(request.Text), "Text is required and cannot exceed 5000 characters.");
        if (string.IsNullOrWhiteSpace(request.Result) || request.Result.Trim().Length > 200)
            ModelState.AddModelError(nameof(request.Result), "Result is required and cannot exceed 200 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var created = await meetingService.CreateResolutionAsync(organizationId, actorId, meetingId, request, cancellationToken);
            return created is null ? NotFound()
                : CreatedAtAction(nameof(GetResolutions), new { meetingId }, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Updates one resolution of a meeting.</summary>
    [HttpPatch("{meetingId:guid}/resolutions/{resolutionId:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<ResolutionResponse>> UpdateResolution(
        Guid meetingId, Guid resolutionId, ResolutionRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (request.Text?.Trim().Length is 0 or > 5000)
            ModelState.AddModelError(nameof(request.Text), "Text cannot be empty or exceed 5000 characters.");
        if (request.Result?.Trim().Length is 0 or > 200)
            ModelState.AddModelError(nameof(request.Result), "Result cannot be empty or exceed 200 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var updated = await meetingService.UpdateResolutionAsync(organizationId, actorId, meetingId, resolutionId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Deletes one resolution of a meeting.</summary>
    [HttpDelete("{meetingId:guid}/resolutions/{resolutionId:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<IActionResult> DeleteResolution(Guid meetingId, Guid resolutionId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        return await meetingService.DeleteResolutionAsync(organizationId, actorId, meetingId, resolutionId, cancellationToken)
            ? NoContent() : NotFound();
    }

    /// <summary>Uploads a meeting attachment as multipart form data.</summary>
    [HttpPost("{meetingId:guid}/attachments")]
    [Authorize(Policy = "MeetingsWrite")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaximumAttachmentRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumAttachmentRequestBytes)]
    public async Task<ActionResult<MeetingAttachmentResponse>> AddAttachment(
        Guid meetingId, [FromForm(Name = "file")] IFormFile? file, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError("file", "Wählen Sie eine Datei für die Sitzungsanlage aus.");
            return ValidationProblem(ModelState);
        }
        if (file.Length > MeetingAttachmentValidator.MaximumSizeBytes)
            return Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Die Sitzungsanlage darf höchstens 10 MiB groß sein.");
        await using var stream = new MemoryStream((int)file.Length);
        await file.CopyToAsync(stream, cancellationToken);
        var data = stream.ToArray();
        var fileName = MeetingAttachmentValidator.NormalizeFileName(file.FileName);
        var contentType = MeetingAttachmentValidator.NormalizeContentType(file.ContentType);
        var created = await meetingService.AddAttachmentAsync(organizationId, actorId, meetingId, fileName, contentType, data, cancellationToken);
        return created is null ? NotFound()
            : CreatedAtAction(nameof(GetAttachment), new { meetingId, attachmentId = created.MeetingAttachmentId }, created);
    }

    /// <summary>Downloads a meeting attachment for an authorized administrator.</summary>
    [HttpGet("{meetingId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> GetAttachment(Guid meetingId, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        var content = await meetingService.GetAttachmentAsync(organizationId, meetingId, attachmentId, cancellationToken);
        if (content is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(content.Data, content.ContentType, content.FileName);
    }

    /// <summary>Lädt das gespeicherte Sitzungsprotokoll als PDF-Dokument herunter.</summary>
    [HttpGet("{meetingId:guid}/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPdf(Guid meetingId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        var content = await meetingService.GetMeetingPdfAsync(organizationId, meetingId, cancellationToken);
        if (content is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(content.Data, "application/pdf", content.FileName);
    }

    /// <summary>Deletes a meeting attachment.</summary>
    [HttpDelete("{meetingId:guid}/attachments/{attachmentId:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<IActionResult> DeleteAttachment(Guid meetingId, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var actorId)) return Forbid();
        return await meetingService.DeleteAttachmentAsync(organizationId, actorId, meetingId, attachmentId, cancellationToken)
            ? NoContent() : NotFound();
    }

    private bool TryGetScope(out Guid organizationId, out Guid actorId) =>
        AdministratorScope.TryGet(User, out organizationId, out actorId);
}

/// <summary>Prüft und normalisiert Dateiname und Medientyp einer Sitzungsanlage.</summary>
public static class MeetingAttachmentValidator
{
    public const int MaximumSizeBytes = 10 * 1024 * 1024;

    /// <summary>Entfernt Pfadanteile und begrenzt den Dateinamen auf 255 Zeichen.</summary>
    public static string NormalizeFileName(string? value)
    {
        var fileName = Path.GetFileName((value ?? "").Trim());
        if (fileName.Length > 255) fileName = fileName[^255..];
        return string.IsNullOrWhiteSpace(fileName) ? "anlage" : fileName;
    }

    /// <summary>Normiert den Medientyp und begrenzt ihn auf 100 Zeichen.</summary>
    public static string NormalizeContentType(string? value)
    {
        var contentType = (value ?? "").Trim();
        if (contentType.Length == 0) contentType = "application/octet-stream";
        if (contentType.Length > 100) contentType = "application/octet-stream";
        return contentType;
    }
}
