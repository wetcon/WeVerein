namespace WeVerein.Api.Domain;

/// <summary>Bildet eine jährliche Beitragsforderung eines Mitglieds für eine Beitragsgruppe ab.</summary>
public sealed class ContributionClaim
{
    public Guid ContributionClaimId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid MemberId { get; set; }
    public Guid ContributionGroupId { get; set; }
    public int ContributionYear { get; set; }
    public Guid? PayerMemberId { get; set; }
    public Guid? ExternalPayerId { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public required string Status { get; set; }
    public bool RequiresApproval { get; set; }
    public Guid? ContributionAgeTierId { get; set; }
    public Guid? FeeExemptionHonorId { get; set; }
    public Guid? ContributionRunId { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? ReturnedAt { get; set; }
    public string? FailureReason { get; set; }
}

/// <summary>Protokolliert ausgeführte SEPA-Abbuchungen und Stornierungen einer Beitragsforderung.</summary>
public sealed class ContributionClaimEvent
{
    public Guid ContributionClaimEventId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid ContributionClaimId { get; set; }
    public Guid? ContributionRunId { get; set; }
    public required string Kind { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Speichert einen prüfbaren Beitragslauf für SEPA-Lastschriften.</summary>
public sealed class ContributionRun
{
    public Guid ContributionRunId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? GroupId { get; set; }
    public int ContributionYear { get; set; }
    public required string GroupingMode { get; set; }
    public required string Status { get; set; }
    public DateOnly? PlannedCollectionDate { get; set; }
    public int PreNotificationLeadDays { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Bewahrt eine erzeugte SEPA-XML-Datei samt Summen und Status auf.</summary>
public sealed class PaymentFile
{
    public Guid PaymentFileId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string PaymentType { get; set; }
    public Guid? ContributionRunId { get; set; }
    public int TransactionCount { get; set; }
    public decimal TotalAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string Status { get; set; }
    public required string FileName { get; set; }
    public byte[] FileData { get; set; } = [];
}

/// <summary>Protokolliert den Versand der Vorabinformation je zahlendem Mitglied und Beitragslauf.</summary>
public sealed class ContributionRunPreNotification
{
    public Guid ContributionRunPreNotificationId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid ContributionRunId { get; set; }
    public Guid? PayerMemberId { get; set; }
    public Guid? ExternalPayerId { get; set; }
    public required string PayerName { get; set; }
    public string? RecipientEmail { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string? ErrorReason { get; set; }
}
