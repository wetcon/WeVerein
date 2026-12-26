namespace WeVerein.Api.Domain;

/// <summary>Fasst einen Massen-Einladungslauf zum Mitgliederzugang mit Auswahl, Status und Zeitpunkten zusammen.</summary>
public sealed class MemberInvitationBatch
{
    public Guid MemberInvitationBatchId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? RetryOfMemberInvitationBatchId { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>Speichert ein einzelnes Mitglied eines Massen-Einladungslaufs samt Ergebnis oder übersprungenem Grund.</summary>
public sealed class MemberInvitationBatchItem
{
    public Guid MemberInvitationBatchItemId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberInvitationBatchId { get; set; }
    public Guid MemberId { get; set; }
    public string? Email { get; set; }
    public required string Status { get; set; }
    public string? Reason { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
}
