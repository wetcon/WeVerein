namespace WeVerein.Api.Domain;

/// <summary>Speichert einen einmaligen, zeitlich begrenzten Passwort-Reset-Token ausschließlich als Hash.</summary>
public sealed class PasswordResetToken
{
    public Guid PasswordResetTokenId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string AccountType { get; set; }
    public Guid AccountId { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
