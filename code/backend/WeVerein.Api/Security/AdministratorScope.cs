using System.Security.Claims;

namespace WeVerein.Api.Security;

public static class AdministratorScope
{
    public static bool TryGet(ClaimsPrincipal user, out Guid organizationId, out Guid actorId)
    {
        var hasOrganization = Guid.TryParse(user.FindFirstValue("organization_id"), out organizationId);
        var hasActor = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out actorId);
        return hasOrganization && organizationId != Guid.Empty && hasActor && actorId != Guid.Empty;
    }
}
