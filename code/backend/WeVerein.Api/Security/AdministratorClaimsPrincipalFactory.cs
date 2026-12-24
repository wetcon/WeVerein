using System.Security.Claims;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace WeVerein.Api.Security;

public sealed class AdministratorClaimsPrincipalFactory(
    UserManager<Administrator> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IOptions<IdentityOptions> optionsAccessor)
    : UserClaimsPrincipalFactory<Administrator, IdentityRole<Guid>>(userManager, roleManager, optionsAccessor)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Administrator user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("organization_id", user.OrganizationId.ToString()));
        return identity;
    }
}
