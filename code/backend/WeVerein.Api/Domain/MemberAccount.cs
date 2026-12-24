namespace WeVerein.Api.Domain;

/// <summary>Bindet einen verifizierten Mitgliederzugang an genau ein Vereinsmitglied.</summary>
public sealed class MemberAccount
{
    public Guid MemberAccountId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public string? PasswordHash { get; set; }
    public string? InvitationHash { get; set; }
    public DateTimeOffset? InvitationExpiresAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public bool IsBlocked { get; set; }
    public int FailedLogins { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public Guid SecurityStamp { get; set; } = Guid.NewGuid();
}

/// <summary>Hält einen Anmeldeversuch im Mitgliederbereich ohne Zugangsdaten fest.</summary>
public sealed class MemberLoginEntry
{
    public Guid MemberLoginEntryId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberAccountId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public required string Result { get; set; }
    public string? IpAddress { get; set; }
    public string? Device { get; set; }
}
