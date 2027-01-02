using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt die administrierte Einladung und den persönlichen Mitgliederzugang bereit.</summary>
[ApiController]
[Route("api/member-access")]
public sealed class MemberAccessController(
    IMemberAccessService access,
    IMemberPortalService portal,
    IEventService events,
    IMeetingService meetings,
    IPasswordResetService passwordReset,
    ILogger<MemberAccessController> logger) : ControllerBase
{
    /// <summary>Maximale Anfragegröße für einen Auslagenersatz-Antrag mit bis zu fünf Belegen und Reserve.</summary>
    private const long MaximumExpenseRequestBytes = 55L * 1024 * 1024;

    /// <summary>Fordert neutral einen Passwort-Reset-Link für einen Mitgliederzugang an.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("PasswordReset")]
    [HttpPost("password-reset/request")]
    public async Task<IActionResult> RequestPasswordReset(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        await passwordReset.RequestMemberAsync(request.Email, cancellationToken);
        return NoContent();
    }

    /// <summary>Bestätigt ein neues Passwort für einen Mitgliederzugang mit gültigem Reset-Token.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("PasswordReset")]
    [HttpPost("password-reset/confirm")]
    public async Task<IActionResult> ConfirmPasswordReset(PasswordResetConfirmRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            return await passwordReset.ConfirmMemberAsync(request.Token, request.Password, cancellationToken)
                ? NoContent() : NotFound();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("password", exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Filtert die Zugänge des eigenen Vereins nach ihrem Anmeldestatus.</summary>
    [Authorize(Policy = "MembersRead")]
    [HttpGet("members")]
    public async Task<ActionResult<IReadOnlyList<MemberAccessResponse>>> List([FromQuery] string? status, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await access.ListAsync(organizationId, status, cancellationToken)); }
        catch (ArgumentException exception) { ModelState.AddModelError("status", exception.Message); return ValidationProblem(ModelState); }
    }

    /// <summary>Liefert den Zugangsstatus eines Mitglieds des eigenen Vereins.</summary>
    [Authorize(Policy = "MembersRead")]
    [HttpGet("members/{memberId:guid}")]
    public async Task<ActionResult<MemberAccessResponse>> Get(Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var result = await access.GetAsync(organizationId, memberId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Sendet eine Einladung an die im Mitgliederprofil gespeicherte Adresse.</summary>
    [Authorize(Policy = "MembersRead")]
    [Authorize(Policy = "MembersWrite")]
    [HttpPost("members/{memberId:guid}/invite")]
    public async Task<IActionResult> Invite(Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return await access.InviteAsync(organizationId, actorId, memberId, cancellationToken) ? NoContent() : NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError("member", exception.Message); return ValidationProblem(ModelState); }
        catch (DfbNetImportConflictException exception) { return Conflict(new ProblemDetails { Status = 409, Title = exception.Message }); }
        catch (SmtpException exception)
        {
            logger.LogWarning("SMTP-Einladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die Einladung konnte nicht versendet werden. Bitte prüfen Sie die SMTP-Konfiguration und versuchen Sie es erneut.");
        }
        catch (SmtpConfigurationException exception)
        {
            logger.LogWarning("SMTP-Einladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die SMTP-Konfiguration ist unvollständig.");
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            logger.LogWarning("SMTP-Einladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die Verbindung zum SMTP-Server ist fehlgeschlagen.");
        }
    }

    /// <summary>Versendet einen neuen Einladungslink und sperrt dabei den bisherigen Zugang samt Sitzungen.</summary>
    [Authorize(Policy = "MembersRead")]
    [Authorize(Policy = "MembersWrite")]
    [HttpPost("members/{memberId:guid}/resend-invitation")]
    public async Task<IActionResult> ResendInvitation(Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return await access.ResendInvitationAsync(organizationId, actorId, memberId, cancellationToken) ? NoContent() : NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError("member", exception.Message); return ValidationProblem(ModelState); }
        catch (DfbNetImportConflictException exception) { return Conflict(new ProblemDetails { Status = 409, Title = exception.Message }); }
        catch (SmtpException exception)
        {
            logger.LogWarning("SMTP-Einladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die Einladung konnte nicht versendet werden. Bitte prüfen Sie die SMTP-Konfiguration und versuchen Sie es erneut.");
        }
        catch (SmtpConfigurationException exception)
        {
            logger.LogWarning("SMTP-Einladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die SMTP-Konfiguration ist unvollständig.");
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            logger.LogWarning("SMTP-Einladung fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Die Verbindung zum SMTP-Server ist fehlgeschlagen.");
        }
    }

    /// <summary>Sperrt einen Mitgliederzugang und alle seine bestehenden Sitzungen.</summary>
    [Authorize(Policy = "MembersRead")]
    [Authorize(Policy = "MembersWrite")]
    [HttpPost("members/{memberId:guid}/block")]
    public async Task<IActionResult> Block(Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        return await access.BlockAsync(organizationId, actorId, memberId, cancellationToken) ? NoContent() : NotFound();
    }

    /// <summary>Hebt eine Kontosperre auf, ohne bestehende Sitzungen wiederherzustellen.</summary>
    [Authorize(Policy = "MembersRead")]
    [Authorize(Policy = "MembersWrite")]
    [HttpPost("members/{memberId:guid}/unblock")]
    public async Task<IActionResult> Unblock(Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return await access.UnblockAsync(organizationId, actorId, memberId, cancellationToken) ? NoContent() : NotFound(); }
        catch (DfbNetImportConflictException exception) { return Conflict(new ProblemDetails { Status = 409, Title = exception.Message }); }
    }

    /// <summary>Verifiziert eine Einladung und aktiviert den persönlichen Zugang.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("MemberLogin")]
    [HttpPost("accept")]
    public async Task<IActionResult> Accept(AcceptMemberInvitationRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try { return await access.AcceptAsync(request, cancellationToken) ? NoContent() : NotFound(); }
        catch (ArgumentException exception) { ModelState.AddModelError("password", exception.Message); return ValidationProblem(ModelState); }
    }

    /// <summary>Meldet ein verifiziertes Mitglied mit eigenständigem Sitzungscookie an.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("MemberLogin")]
    [HttpPost("login")]
    public async Task<IActionResult> Login(MemberLoginRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var device = Request.Headers.UserAgent.ToString();
        if (device.Length > 500) device = device[..500];
        var account = await access.AuthenticateAsync(
            request, cancellationToken, HttpContext.Connection.RemoteIpAddress?.ToString(), device);
        if (account is null) return Unauthorized();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, account.MemberAccountId.ToString()),
            new Claim("member_stamp", account.SecurityStamp.ToString())], "MemberPortal");
        await BrowserDevice.ReleaseAsync(HttpContext, account.MemberAccountId);
        await HttpContext.SignInAsync("MemberPortal", new ClaimsPrincipal(identity));
        return NoContent();
    }

    /// <summary>Gibt ausschließlich Namen der direkt zugeordneten Beitragsmitglieder zurück.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("payer-members")]
    public async Task<ActionResult<IReadOnlyList<MemberPayerDependentResponse>>> PayerMembers(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await access.DependentsAsync(accountId, cancellationToken));
    }

    /// <summary>Zeigt dem angemeldeten Mitglied seine eigenen Beitragsgruppen und direkten Zahlendenbeziehungen.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("contribution-overview")]
    public async Task<ActionResult<MemberContributionOverviewResponse>> ContributionOverview(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await access.ContributionOverviewAsync(accountId, cancellationToken));
    }

    /// <summary>Liefert das gepflegte Logo ausschließlich für den Verein der gültigen Mitgliedersitzung.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("organization-logo")]
    public async Task<IActionResult> OrganizationLogo([FromServices] WeVereinDbContext db,
        [FromServices] AdministrationService administration, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!TryGetAccountId(out var accountId)) return Forbid();
        var organizationId = await db.MemberAccounts.AsNoTracking().Where(item => item.MemberAccountId == accountId)
            .Select(item => (Guid?)item.OrganizationId).SingleOrDefaultAsync(cancellationToken);
        if (organizationId is not { } id) return Unauthorized();
        var logo = await administration.GetOrganizationLogoAsync(id, cancellationToken);
        return logo is null ? NoContent() : File(logo.ImageData, logo.ContentType);
    }

    /// <summary>Liefert das eigene freigegebene Profil des angemeldeten Mitglieds.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("profile")]
    public async Task<ActionResult<MemberPortalProfileResponse>> Profile(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await portal.GetProfileAsync(accountId, cancellationToken));
    }

    /// <summary>Ändert freigegebene eigene Profilfelder des angemeldeten Mitglieds.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPut("profile")]
    public async Task<ActionResult<MemberPortalProfileResponse>> UpdateProfile(
        MemberPortalProfileUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return Ok(await portal.UpdateProfileAsync(accountId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Liefert die persönlichen Benachrichtigungseinstellungen des Mitglieds.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("preferences")]
    public async Task<ActionResult<PortalPreferenceResponse>> Preferences(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await portal.GetPreferencesAsync(accountId, cancellationToken));
    }

    /// <summary>Speichert die Benachrichtigungseinstellungen des Mitglieds.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPut("preferences")]
    public async Task<ActionResult<PortalPreferenceResponse>> UpdatePreferences(
        PortalPreferenceUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        if (request.NotificationSettings?.Keys.Any(key => key != "email") == true) return BadRequest();
        return Ok(await portal.UpdateNotificationSettingsAsync(accountId, request, cancellationToken));
    }

    /// <summary>Listet die eigenen Anträge des angemeldeten Mitglieds.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("requests")]
    public async Task<ActionResult<IReadOnlyList<MemberRequestResponse>>> OwnRequests(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await portal.ListOwnRequestsAsync(accountId, cancellationToken));
    }

    /// <summary>Legt einen neuen Selbstbedienungsantrag des angemeldeten Mitglieds an.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPost("requests")]
    [Consumes("application/json")]
    public async Task<ActionResult<MemberRequestResponse>> CreateRequest(
        CreateMemberRequestRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return StatusCode(StatusCodes.Status201Created,
                await portal.CreateRequestAsync(accountId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Legt einen Auslagenersatz-Antrag mit Beschreibung, Betrag und Belegen atomar an.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPost("requests")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaximumExpenseRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumExpenseRequestBytes)]
    public async Task<ActionResult<MemberRequestResponse>> CreateExpenseRequest(
        [FromForm(Name = "requestType")] string? requestType, [FromForm(Name = "note")] string? note,
        [FromForm(Name = "amount")] string? amount,
        [FromForm(Name = "attachments")] List<IFormFile>? attachments, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var uploads = new List<MemberRequestAttachmentUpload>();
            if (attachments is not null)
            {
                foreach (var file in attachments)
                {
                    if (file.Length > MemberRequestAttachmentValidator.MaximumSizeBytes)
                        return Problem(statusCode: StatusCodes.Status413PayloadTooLarge,
                            title: "Ein Beleg darf höchstens 10 MiB groß sein.");
                    await using var stream = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(stream, cancellationToken);
                    uploads.Add(new MemberRequestAttachmentUpload(file.FileName, stream.ToArray()));
                }
            }
            var created = await portal.CreateExpenseRequestAsync(accountId, new CreateExpenseReimbursementRequest
            {
                RequestType = requestType,
                Note = note,
                Amount = amount,
                Attachments = uploads
            }, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(requestType), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liefert einen Beleg eines eigenen Antrags ausschließlich für das angemeldete Mitglied.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("requests/{requestId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> RequestAttachment(
        Guid requestId, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        var content = await portal.GetOwnRequestAttachmentAsync(accountId, requestId, attachmentId, cancellationToken);
        if (content is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Disposition"] =
            $"inline; filename*=UTF-8''{Uri.EscapeDataString(content.FileName)}";
        return File(content.Data, content.MimeType);
    }

    /// <summary>Liefert ausschließlich eigene Bankverbindungen und Mandate des Mitglieds.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("payment-details")]
    public async Task<ActionResult<MemberPaymentDetailsResponse>> PaymentDetails(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await portal.GetPaymentDetailsAsync(accountId, cancellationToken));
    }

    /// <summary>Speichert die eigene Bankverbindung des zahlenden Mitglieds.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPut("bank-account")]
    public async Task<ActionResult<MemberBankAccountResponse>> SaveBankAccount(
        MemberBankAccountRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return Ok(await portal.SaveBankAccountAsync(accountId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Erteilt ein Online-Mandat für eine eigene Bankverbindung.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPost("mandates")]
    public async Task<ActionResult<MemberMandateResponse>> CreateMandate(
        CreateMemberMandateRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return StatusCode(StatusCodes.Status201Created,
                await portal.CreateMandateAsync(accountId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liefert die eigenen Beitragsforderungen, SEPA-Abbuchungen und Stornierungen.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("payment-history")]
    public async Task<ActionResult<MemberPaymentHistoryResponse>> PaymentHistory(CancellationToken cancellationToken)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await portal.GetPaymentHistoryAsync(accountId, cancellationToken));
    }

    /// <summary>Liefert die Portal-Einstellungen eines Mitglieds für die Administration.</summary>
    [Authorize(Policy = "MembersRead")]
    [HttpGet("members/{memberId:guid}/portal-preferences")]
    public async Task<ActionResult<PortalPreferenceResponse>> MemberPreferences(
        Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        var result = await portal.GetMemberPreferencesAsync(organizationId, memberId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Ändert die freigegebenen Profilfelder und Benachrichtigungseinstellungen eines Mitglieds.</summary>
    [Authorize(Policy = "MembersRead")]
    [Authorize(Policy = "MembersWrite")]
    [HttpPut("members/{memberId:guid}/portal-preferences")]
    public async Task<ActionResult<PortalPreferenceResponse>> UpdateMemberPreferences(
        Guid memberId, PortalPreferenceUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await portal.UpdateMemberPreferencesAsync(organizationId, memberId, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liefert dem angemeldeten Mitglied die Termine seiner freigegebenen Zielgruppen.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("events")]
    public async Task<ActionResult<IReadOnlyList<MemberEventResponse>>> Events(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await events.GetMemberEventsAsync(accountId, cancellationToken));
    }

    /// <summary>Liefert die iCalendar-Datei eines sichtbaren Termins oder bestätigten Kurstermins.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("events/{eventId:guid}/calendar.ics")]
    public async Task<IActionResult> EventCalendar(Guid eventId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        var calendar = await events.GetMemberCalendarAsync(accountId, eventId, cancellationToken);
        if (calendar is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(calendar.Content, "text/calendar; charset=utf-8", calendar.FileName);
    }

    /// <summary>Speichert die Teilnahme oder Absage eines Mitglieds für einen sichtbaren Termin.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPut("events/{eventId:guid}/participation")]
    public async Task<ActionResult<MemberEventResponse>> RespondToEvent(
        Guid eventId, MemberEventParticipationRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        if (request.Status is not ("Confirmed" or "Declined"))
        {
            ModelState.AddModelError(nameof(request.Status), "Status must be Confirmed or Declined.");
            return ValidationProblem(ModelState);
        }
        try
        {
            Response.Headers.CacheControl = "no-store";
            return Ok(await events.RespondToEventAsync(accountId, eventId, request.Status, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request.Status), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (EventConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }

    /// <summary>Liefert die für das Mitglied freigegebenen veröffentlichten Sitzungen samt Unterlagen.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("meetings")]
    public async Task<ActionResult<IReadOnlyList<MeetingResponse>>> Meetings(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await meetings.GetPublishedMeetingsForMemberAsync(accountId, cancellationToken));
    }

    /// <summary>Lädt eine Sitzungsanlage herunter, sofern Sitzung und Zielgruppe freigegeben sind.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpGet("meetings/{meetingId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> MeetingAttachment(
        Guid meetingId, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        var content = await meetings.GetMemberAttachmentAsync(accountId, meetingId, attachmentId, cancellationToken);
        if (content is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(content.Data, content.ContentType, content.FileName);
    }

    /// <summary>Beendet die persönliche Mitgliedersitzung.</summary>
    [Authorize(Policy = "MemberPortal")]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await BrowserDevice.ReleaseAsync(HttpContext);
        await HttpContext.SignOutAsync("MemberPortal");
        return NoContent();
    }

    /// <summary>Liest die Mitgliedskontokennung aus der persönlichen Sitzung.</summary>
    private bool TryGetAccountId(out Guid accountId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out accountId);
}
