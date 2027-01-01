using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet Kurse, Anmeldungen, Warteliste, Teilnehmerlisten und Kurs-Einbettung in der Vereinsverwaltung.</summary>
[ApiController]
[Authorize]
[Route("api/courses")]
public sealed class CoursesController(ICourseService courses) : ControllerBase
{
    /// <summary>Meldet, ob das angemeldete Konto Kurszugriff über Recht oder Kursleitung besitzt.</summary>
    [HttpGet("access")]
    public async Task<ActionResult<CourseAccessResponse>> Access(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return Ok(new CourseAccessResponse(await courses.HasCourseAccessAsync(organizationId, actorId, cancellationToken)));
    }

    /// <summary>Listet die für das Konto sichtbaren Kurse.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CourseResponse>>> List(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await courses.ListCoursesAsync(organizationId, actorId, cancellationToken));
    }

    /// <summary>Liefert einen einzelnen sichtbaren Kurs.</summary>
    [HttpGet("{courseId:guid}")]
    public async Task<ActionResult<CourseResponse>> Get(Guid courseId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var result = await courses.GetCourseAsync(organizationId, actorId, courseId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Legt einen Kurs an.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpPost]
    public async Task<ActionResult<CourseResponse>> Create(CourseRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await courses.CreateCourseAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { courseId = result.CourseId }, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Ändert einen Kurs oder veröffentlicht beziehungsweise veröffentlicht ihn zurück.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpPatch("{courseId:guid}")]
    public async Task<ActionResult<CourseResponse>> Update(
        Guid courseId, CourseRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await courses.UpdateCourseAsync(organizationId, actorId, courseId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liefert die auswählbaren Administrationskonten als Kursleitung.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpGet("available-leaders")]
    public async Task<ActionResult<IReadOnlyList<CourseLeaderResponse>>> AvailableLeaders(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await courses.ListAvailableLeadersAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert Vereinskennung und Link für die Kurs-Einbettung.</summary>
    [HttpGet("embed-settings")]
    public async Task<ActionResult<CourseEmbedSettingsResponse>> EmbedSettings(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!await courses.HasCourseAccessAsync(organizationId, actorId, cancellationToken)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await courses.GetEmbedSettingsAsync(organizationId, cancellationToken));
    }

    /// <summary>Speichert den Mitgliederbereich-Link für die Kursansicht.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpPut("embed-settings")]
    public async Task<ActionResult<CourseEmbedSettingsResponse>> UpdateEmbedSettings(
        CourseEmbedSettingsRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await courses.UpdateEmbedSettingsAsync(organizationId, actorId, request, cancellationToken);
            return Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Listet Anmeldungen und Warteliste eines Kurses.</summary>
    [HttpGet("{courseId:guid}/enrollments")]
    public async Task<ActionResult<IReadOnlyList<CourseEnrollmentAdminResponse>>> Enrollments(
        Guid courseId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await courses.ListEnrollmentsAsync(organizationId, actorId, courseId, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Storniert eine Anmeldung in der Verwaltung.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpPost("{courseId:guid}/enrollments/{enrollmentId:guid}/cancel")]
    public async Task<ActionResult<CourseEnrollmentAdminResponse>> CancelEnrollment(
        Guid courseId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await courses.CancelEnrollmentAsync(organizationId, actorId, courseId, enrollmentId, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Markiert eine Kursgebühr manuell als bezahlt.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpPost("{courseId:guid}/enrollments/{enrollmentId:guid}/mark-paid")]
    public async Task<ActionResult<CourseEnrollmentAdminResponse>> MarkPaid(
        Guid courseId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await courses.MarkEnrollmentPaidAsync(organizationId, actorId, courseId, enrollmentId, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Exportiert die Teilnehmerliste eines Kurses als CSV-Datei.</summary>
    [HttpGet("{courseId:guid}/export")]
    public async Task<IActionResult> Export(Guid courseId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var file = await courses.ExportEnrollmentsAsync(organizationId, actorId, courseId, cancellationToken);
            if (file is null) return NotFound();
            Response.Headers.CacheControl = "no-store";
            return File(file.Data, file.ContentType, file.FileName);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Versendet eine Nachricht an alle bestätigten Teilnehmenden.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpPost("{courseId:guid}/email")]
    public async Task<ActionResult<CourseEmailResultResponse>> EmailParticipants(
        Guid courseId, CourseEmailRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await courses.EmailParticipantsAsync(organizationId, actorId, courseId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Markiert die Anwesenheit einer Anmeldung bei einem Kurstermin.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [HttpPut("{courseId:guid}/sessions/{sessionId:guid}/enrollments/{enrollmentId:guid}/attendance")]
    public async Task<ActionResult<CourseAttendanceResponse>> SetAttendance(
        Guid courseId, Guid sessionId, Guid enrollmentId, CourseAttendanceRequest request,
        CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        var result = await courses.SetAttendanceAsync(organizationId, actorId, courseId, sessionId, enrollmentId,
            request.Attended, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}

/// <summary>Enthält den Zugriffsstatus des Kursbereichs für die Navigation.</summary>
public sealed record CourseAccessResponse(bool HasAccess);

/// <summary>Listet externe Teilnehmende mit Buchungshistorie.</summary>
[ApiController]
[Authorize(Policy = "CoursesRead")]
[Route("api/course-participants")]
public sealed class CourseParticipantsController(ICourseService courses) : ControllerBase
{
    /// <summary>Liefert Teilnehmende der Organisation mit optionalem Suchbegriff.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ParticipantResponse>>> List(
        [FromQuery] string? search, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await courses.ListParticipantsAsync(organizationId, search, cancellationToken));
    }
}

/// <summary>Verwaltet gebündelte Kursläufe und den Kursgebühr-Einzug.</summary>
[ApiController]
[Authorize]
[Route("api/course-payment-runs")]
public sealed class CoursePaymentRunsController(ICoursePaymentService runs) : ControllerBase
{
    /// <summary>Listet die Kursläufe der Organisation für Konten mit Kurs- und Finanzberechtigung.</summary>
    [Authorize(Policy = "CoursesRead")]
    [Authorize(Policy = "FinanceReadOrWrite")]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CoursePaymentRunSummaryResponse>>> List(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await runs.ListAsync(organizationId, cancellationToken));
    }

    /// <summary>Liefert einen Kurslauf mit Vorschau und Exportblockern für Konten mit Kurs- und Finanzberechtigung.</summary>
    [Authorize(Policy = "CoursesRead")]
    [Authorize(Policy = "FinanceReadOrWrite")]
    [HttpGet("{runId:guid}")]
    public async Task<ActionResult<CoursePaymentRunResponse>> Get(Guid runId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var result = await runs.GetAsync(organizationId, runId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Legt einen vorbereiteten Kurslauf für Konten mit Kurs- und Finanzschreibrecht an.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [Authorize(Policy = "FinanceWrite")]
    [HttpPost]
    public async Task<ActionResult<CoursePaymentRunResponse>> Create(
        CreateCoursePaymentRunRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await runs.CreateAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { runId = result.CoursePaymentRunId }, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Löscht einen vorbereiteten Kurslauf für Konten mit Kurs- und Finanzschreibrecht.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [Authorize(Policy = "FinanceWrite")]
    [HttpDelete("{runId:guid}")]
    public async Task<IActionResult> Delete(Guid runId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await runs.DeleteAsync(organizationId, actorId, runId, cancellationToken) ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Erzeugt nach Bestätigung und Finanzberechtigung die Kurs-SEPA-Datei.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [Authorize(Policy = "FinanceWrite")]
    [HttpPost("{runId:guid}/export")]
    public async Task<ActionResult<CoursePaymentRunResponse>> Export(
        Guid runId, ExportCoursePaymentRunRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await runs.ExportAsync(organizationId, actorId, runId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Bestätigt den erfolgreichen Einzug eines Kurslaufs für Konten mit Kurs- und Finanzschreibrecht.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [Authorize(Policy = "FinanceWrite")]
    [HttpPost("{runId:guid}/confirm-collection")]
    public async Task<ActionResult<CoursePaymentRunResponse>> ConfirmCollection(
        Guid runId, ConfirmCoursePaymentCollectionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await runs.ConfirmCollectionAsync(organizationId, actorId, runId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Erfasst eine Rückgabe für eine Kursgebühr des Kurslaufs für Konten mit Kurs- und Finanzschreibrecht.</summary>
    [Authorize(Policy = "CoursesWrite")]
    [Authorize(Policy = "FinanceWrite")]
    [HttpPost("{runId:guid}/enrollments/{enrollmentId:guid}/return")]
    public async Task<ActionResult<CoursePaymentRunResponse>> ReturnEnrollment(
        Guid runId, Guid enrollmentId, ReturnCoursePaymentRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            var result = await runs.ReturnEnrollmentAsync(organizationId, actorId, runId, enrollmentId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }
}

/// <summary>Stellt die einbettbare öffentliche Kursansicht und die externe Buchung ohne Teilnehmerdaten bereit.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/courses")]
public sealed class PublicCoursesController(ICourseService courses) : ControllerBase
{
    /// <summary>Liefert veröffentlichte Kurse eines Vereins optional gefiltert nach Kategorie oder Einzelkurs.</summary>
    [HttpGet("{organizationId:guid}")]
    public async Task<ActionResult<PublicCourseCatalogResponse>> Catalog(
        Guid organizationId, [FromQuery] string? category, [FromQuery] Guid? courseId,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await courses.GetPublicCatalogAsync(organizationId, category, courseId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Nimmt eine externe Kursanmeldung entgegen; die Ratenbegrenzung gilt gemeinsam mit der Online-Aufnahme.</summary>
    [EnableRateLimiting("PublicForms")]
    [HttpPost("{organizationId:guid}/enrollments")]
    public async Task<ActionResult<PublicCourseEnrollmentResponse>> Enroll(
        Guid organizationId, PublicCourseEnrollmentRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var fallback = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
            var result = await courses.SubmitPublicEnrollmentAsync(organizationId, request, fallback, cancellationToken);
            return result is null ? NotFound() : StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Bestätigt eine externe Anmeldung über das einmalige E-Mail-Token.</summary>
    [HttpPost("enrollments/confirm")]
    public async Task<ActionResult<PublicCourseConfirmationResponse>> Confirm(
        PublicCourseConfirmationRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await courses.ConfirmPublicEnrollmentAsync(request.Token ?? "", cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}

/// <summary>Stellt Kursbuchungen, Warteliste und Platzbestätigung für die Mitglieder-App bereit.</summary>
[ApiController]
[Authorize(Policy = "MemberPortal")]
[Route("api/member-access/courses")]
public sealed class MemberCoursesController(ICourseService courses) : ControllerBase
{
    /// <summary>Liefert die für Mitglieder buchbaren veröffentlichten Kurse.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MemberAvailableCourseResponse>>> Available(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await courses.GetMemberCoursesAsync(accountId, cancellationToken));
    }

    /// <summary>Liefert die auswählbaren Personen der Zahlergemeinschaft des Mitglieds.</summary>
    [HttpGet("payer-group")]
    public async Task<ActionResult<IReadOnlyList<MemberPayerGroupMemberResponse>>> PayerGroup(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await courses.GetMemberPayerGroupAsync(accountId, cancellationToken));
    }

    /// <summary>Liefert die eigenen Kursbuchungen und die Buchungen für Personen der Zahlergemeinschaft.</summary>
    [HttpGet("my")]
    public async Task<ActionResult<IReadOnlyList<MemberCourseEnrollmentResponse>>> My(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await courses.GetMemberEnrollmentsAsync(accountId, cancellationToken));
    }

    /// <summary>Bucht einen Kurs als Mitglied für sich selbst oder eine Person der Zahlergemeinschaft.</summary>
    [HttpPost("{courseId:guid}/enrollments")]
    public async Task<ActionResult<MemberCourseEnrollmentResponse>> Enroll(
        Guid courseId, MemberCourseEnrollmentRequest? request, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await courses.EnrollMemberAsync(accountId, new MemberCourseEnrollmentRequest
            {
                CourseId = courseId, Answers = request?.Answers, TargetMemberId = request?.TargetMemberId
            }, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Storniert eine eigene Kursbuchung oder eine Buchung für eine Person der Zahlergemeinschaft.</summary>
    [HttpPost("enrollments/{enrollmentId:guid}/cancel")]
    public async Task<ActionResult<MemberCourseEnrollmentResponse>> Cancel(
        Guid enrollmentId, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await courses.CancelMemberEnrollmentAsync(accountId, enrollmentId, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Bestätigt einen nachgerückten Platz innerhalb der 24-Stunden-Frist.</summary>
    [HttpPost("enrollments/{enrollmentId:guid}/confirm")]
    public async Task<ActionResult<MemberCourseEnrollmentResponse>> ConfirmOffered(
        Guid enrollmentId, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await courses.ConfirmMemberOfferedPlaceAsync(accountId, enrollmentId, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = exception.Message });
        }
    }

    /// <summary>Liest die Mitgliederkontokennung aus der Mitgliedersitzung.</summary>
    private bool TryGetAccountId(out Guid accountId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out accountId) && accountId != Guid.Empty;
}
