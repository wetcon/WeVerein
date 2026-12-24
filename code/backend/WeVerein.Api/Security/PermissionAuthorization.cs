using System.Security.Claims;
using WeVerein.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Security;

/// <summary>Beschreibt eine für den Zugriff erforderliche Berechtigung.</summary>
public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
/// <summary>Beschreibt den Zugriff bei Vorliegen mindestens einer der aufgeführten Berechtigungen.</summary>
public sealed record AnyPermissionRequirement(params string[] Permissions) : IAuthorizationRequirement;
/// <summary>Verlangt ein aktives Administrationskonto.</summary>
public sealed record ActiveAdministratorRequirement : IAuthorizationRequirement;

/// <summary>Prüft, ob das angemeldete Administrationskonto aktiv ist.</summary>
public sealed class ActiveAdministratorHandler(WeVereinDbContext dbContext)
    : AuthorizationHandler<ActiveAdministratorRequirement>
{
    /// <summary>Prüft den aktuellen Status des organisationsgebundenen Kontos.</summary>
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ActiveAdministratorRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var administratorId) ||
            !Guid.TryParse(context.User.FindFirstValue("organization_id"), out var organizationId))
            return;

        if (await dbContext.Users.AnyAsync(user =>
                user.Id == administratorId &&
                user.OrganizationId == organizationId &&
                user.Status == "Active"))
            context.Succeed(requirement);
    }
}

/// <summary>Prüft, ob mindestens eine der geforderten Berechtigungen vorliegt.</summary>
public sealed class AnyPermissionAuthorizationHandler(WeVereinDbContext dbContext)
    : AuthorizationHandler<AnyPermissionRequirement>
{
    /// <summary>Ermittelt direkte und rollenbasierte Rechte und lässt den Zugriff bei einer passenden Berechtigung zu.</summary>
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AnyPermissionRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var administratorId) ||
            !Guid.TryParse(context.User.FindFirstValue("organization_id"), out var organizationId))
        {
            return;
        }

        var permissions = await EffectivePermissions.GetAsync(
            dbContext, organizationId, administratorId, CancellationToken.None);
        if (requirement.Permissions.Any(permissions.Contains))
            context.Succeed(requirement);
    }
}

/// <summary>Prüft Berechtigungen anhand des aktuellen Datenbankstands.</summary>
public sealed class PermissionAuthorizationHandler(WeVereinDbContext dbContext)
    : AuthorizationHandler<PermissionRequirement>
{
    /// <summary>Ermittelt direkte und rollenbasierte Rechte für die aktuelle Anfrage.</summary>
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var administratorId) ||
            !Guid.TryParse(context.User.FindFirstValue("organization_id"), out var organizationId))
        {
            return;
        }

        var permissions = await EffectivePermissions.GetAsync(
            dbContext, organizationId, administratorId, CancellationToken.None);
        if (permissions.Contains(requirement.Permission))
            context.Succeed(requirement);
    }
}
