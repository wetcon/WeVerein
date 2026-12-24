namespace WeVerein.Api.Domain;

/// <summary>Bewahrt die Bankverbindung eines zahlenden Mitglieds oder eines externen Zahlers.</summary>
public sealed class MemberBankAccount
{
    public Guid MemberBankAccountId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? PayerMemberId { get; set; }
    public Guid? ExternalPayerId { get; set; }
    public string? AccountHolder { get; set; }
    public string? Iban { get; set; }
    public string? Bic { get; set; }
    public string? BankName { get; set; }
}

/// <summary>Bewahrt eine Mandatsreferenz und die überprüfungsbedürftigen Angaben zum zahlenden Konto.</summary>
public sealed class DirectDebitMandate
{
    public Guid DirectDebitMandateId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? PayerMemberId { get; set; }
    public Guid? ExternalPayerId { get; set; }
    public Guid? MemberBankAccountId { get; set; }
    public required string MandateReference { get; set; }
    public DateOnly? GrantedAt { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public required string Status { get; set; }
    public string? AuthorizationEvidence { get; set; }
    public string? SourceIndicator { get; set; }
    public bool RequiresReview { get; set; }
}

/// <summary>Bewahrt das hochgeladene Mandatsformular getrennt von den Mandatsfeldern auf.</summary>
public sealed class DirectDebitMandateDocument
{
    public Guid DirectDebitMandateId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public byte[] FileData { get; set; } = [];
    public DateTimeOffset UploadedAt { get; set; }
}
