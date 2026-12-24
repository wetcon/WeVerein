using Microsoft.AspNetCore.Identity;

namespace WeVerein.Api.Domain;

public sealed class Administrator : IdentityUser<Guid>
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset? LastLoginAt { get; set; }
}
