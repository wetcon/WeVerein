using WeVerein.Api.Contracts;
using WeVerein.Api.Domain;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeVerein.Api.Services;
using WeVerein.Api.Data;
using WeVerein.Api.Security;

namespace WeVerein.Api.Controllers;

/// <summary>Authentifiziert Administrationskonten und stellt ihren Sitzungsstatus bereit.</summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    SignInManager<Administrator> signInManager,
    UserManager<Administrator> userManager,
    AdministrationService administration,
    IPasswordResetService passwordReset,
    WeVereinDbContext dbContext) : ControllerBase
{
    /// <summary>Fordert neutral einen Passwort-Reset-Link für ein Administrationskonto an.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("PasswordReset")]
    [HttpPost("password-reset/request")]
    public async Task<IActionResult> RequestPasswordReset(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        await passwordReset.RequestAdministratorAsync(request.Email, cancellationToken);
        return NoContent();
    }

    /// <summary>Bestätigt ein neues Passwort für ein Administrationskonto mit gültigem Reset-Token.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("PasswordReset")]
    [HttpPost("password-reset/confirm")]
    public async Task<IActionResult> ConfirmPasswordReset(PasswordResetConfirmRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            return await passwordReset.ConfirmAdministratorAsync(request.Token, request.Password, cancellationToken)
                ? NoContent() : NotFound();
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("password", exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Meldet ein aktives Administrationskonto mit seinen Zugangsdaten an.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("AdminLogin")]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var administrator = await userManager.FindByEmailAsync(request.Email);
        if (administrator is null)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Anmeldung fehlgeschlagen."
            });
        }

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var device = Request.Headers.UserAgent.ToString();
        if (device.Length > 500) device = device[..500];
        if (administrator.Status != "Active")
        {
            await administration.RecordLoginAsync(administrator, "Failed", ipAddress, device, HttpContext.RequestAborted);
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Anmeldung fehlgeschlagen."
            });
        }

        var result = await signInManager.PasswordSignInAsync(
            administrator,
            request.Password,
            request.RememberMe,
            lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            await administration.RecordLoginAsync(administrator, "Failed", ipAddress, device, HttpContext.RequestAborted);
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Anmeldung fehlgeschlagen."
            });
        }

        await administration.RecordLoginAsync(administrator, "Succeeded", ipAddress, device, HttpContext.RequestAborted);
        return NoContent();
    }

    /// <summary>Gibt das angemeldete Administrationskonto nach serverseitiger Zugriffsprüfung zurück.</summary>
    [Authorize]
    [HttpGet("session")]
    [ProducesResponseType<AdministratorSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdministratorSessionResponse>> Session(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var administrator = await userManager.GetUserAsync(User);
        if (administrator is null)
        {
            return Unauthorized();
        }
        if (string.IsNullOrWhiteSpace(administrator.Email))
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError,
                title: "Die Sitzungsdaten sind unvollständig.");
        }

        Response.Headers.CacheControl = "no-store";
        var permissions = (await EffectivePermissions.GetAsync(
                dbContext, administrator.OrganizationId, administrator.Id, cancellationToken))
            .OrderBy(permission => permission, StringComparer.Ordinal)
            .ToArray();
        var organizationName = await dbContext.Organizations.AsNoTracking()
            .Where(organization => organization.OrganizationId == administrator.OrganizationId)
            .Select(organization => organization.Name)
            .SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(organizationName))
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError,
                title: "Die Organisationsdaten der Sitzung sind unvollständig.");
        }

        return Ok(new AdministratorSessionResponse(administrator.Email, permissions, organizationName));
    }

    /// <summary>Beendet die Sitzung des angemeldeten Administrationskontos.</summary>
    [Authorize(Policy = "AuthenticatedSession")]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return NoContent();
    }
}

/// <summary>Enthält die Zugangsdaten und die gewünschte Sitzungsdauer für eine Anmeldung.</summary>
public sealed record LoginRequest(
    [param: Required, EmailAddress] string Email,
    [param: Required] string Password,
    bool RememberMe);

/// <summary>Enthält Anzeigeinformation und Modulberechtigungen der aktuellen Administrationssitzung.</summary>
public sealed record AdministratorSessionResponse(
    string Email, IReadOnlyList<string> Permissions, string OrganizationName);
