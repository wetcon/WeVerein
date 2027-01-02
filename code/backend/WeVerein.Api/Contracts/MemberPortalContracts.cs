namespace WeVerein.Api.Contracts;

/// <summary>Enthält die freigegebenen Profilfelder und Benachrichtigungseinstellungen eines Mitglieds.</summary>
public sealed record PortalPreferenceResponse(
    IReadOnlyList<string> VisibleProfileFields,
    IReadOnlyDictionary<string, bool> NotificationSettings);

/// <summary>Ändert die freigegebenen Profilfelder oder Benachrichtigungseinstellungen.</summary>
public sealed class PortalPreferenceUpdateRequest
{
    public IReadOnlyList<string>? VisibleProfileFields { get; init; }
    public IReadOnlyDictionary<string, bool>? NotificationSettings { get; init; }
}

/// <summary>Enthält das eigene freigegebene Profil eines angemeldeten Mitglieds.</summary>
public sealed record MemberPortalProfileResponse(
    Guid MemberId,
    string MemberType,
    string? FirstName,
    string? LastName,
    string? CompanyName,
    DateOnly? BirthDate,
    MemberAddressResponse? Address,
    string? Phone,
    string? Mobile,
    IReadOnlyList<string> EditableFields,
    IReadOnlyDictionary<string, bool> NotificationSettings,
    IReadOnlyList<MemberPortalHonorResponse>? Honors = null,
    long? MemberNumber = null);

/// <summary>Beschreibt eine dem angemeldeten Mitglied zugeordnete Ehrung schreibgeschützt.</summary>
public sealed record MemberPortalHonorResponse(
    Guid HonorId,
    string Name,
    string? Description,
    DateOnly? AwardedAt);

/// <summary>Ändert freigegebene eigene Profilfelder des angemeldeten Mitglieds.</summary>
public sealed class MemberPortalProfileUpdateRequest
{
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? CompanyName { get; init; }
    public DateOnly? BirthDate { get; init; }
    public MemberAddressRequest? Address { get; init; }
    public string? Phone { get; init; }
    public string? Mobile { get; init; }
}

/// <summary>Legt einen Selbstbedienungsantrag eines Mitglieds an.</summary>
public sealed class CreateMemberRequestRequest
{
    public string? RequestType { get; init; }
    public IReadOnlyDictionary<string, string?>? Payload { get; init; }
}

/// <summary>Entscheidet über einen eingereichten Mitgliedsantrag.</summary>
public sealed class MemberRequestDecisionRequest
{
    public string? Decision { get; init; }
    public string? Note { get; init; }
}

/// <summary>Beschreibt die Metadaten eines Belegs an einem Mitgliedsantrag.</summary>
public sealed record MemberRequestAttachmentResponse(
    Guid MemberRequestAttachmentId,
    string FileName,
    string MimeType,
    long SizeBytes);

/// <summary>Enthält einen geprüften Beleginhalt zur geschützten Auslieferung.</summary>
public sealed record MemberRequestAttachmentContent(
    string FileName,
    string MimeType,
    byte[] Data);

/// <summary>Enthält eine hochgeladene Belegdatei vor der Prüfung durch den Antragsservice.</summary>
public sealed record MemberRequestAttachmentUpload(string FileName, byte[] Content);

/// <summary>Erfasst einen Auslagenersatz-Antrag mit Pflichtbeschreibung, Pflichtbetrag und Belegen.</summary>
public sealed class CreateExpenseReimbursementRequest
{
    public string? RequestType { get; init; }
    public string? Note { get; init; }
    public string? Amount { get; init; }
    public IReadOnlyList<MemberRequestAttachmentUpload>? Attachments { get; init; }
}

/// <summary>Beschreibt einen Mitgliedsantrag samt Antragsdaten, Entscheidung und Belegen.</summary>
public sealed record MemberRequestResponse(
    Guid MemberRequestId,
    Guid MemberId,
    string MemberName,
    string RequestType,
    IReadOnlyDictionary<string, string?> Payload,
    DateTimeOffset SubmittedAt,
    string Status,
    Guid? ReviewedBy,
    string? ReviewedByName,
    DateTimeOffset? ReviewedAt,
    string? DecisionNote,
    decimal? Amount = null,
    IReadOnlyList<MemberRequestAttachmentResponse>? Attachments = null);

/// <summary>Erfasst oder ändert die eigene Bankverbindung eines zahlenden Mitglieds.</summary>
public sealed class MemberBankAccountRequest
{
    public string? Iban { get; init; }
    public string? AccountHolder { get; init; }
    public string? Bic { get; init; }
    public string? BankName { get; init; }
}

/// <summary>Beschreibt eine Bankverbindung im persönlichen Mitgliederbereich.</summary>
public sealed record MemberBankAccountResponse(
    Guid MemberBankAccountId,
    string? Iban,
    string? AccountHolder,
    string? Bic,
    string? BankName);

/// <summary>Beschreibt ein Mandat im persönlichen Mitgliederbereich.</summary>
public sealed record MemberMandateResponse(
    Guid DirectDebitMandateId,
    Guid? MemberBankAccountId,
    string MandateReference,
    DateOnly? GrantedAt,
    DateOnly? ValidFrom,
    string Status,
    bool HasAuthorizationEvidence,
    bool RequiresReview);

/// <summary>Enthält ausschließlich die eigenen Bankverbindungen und Mandate des Mitglieds.</summary>
public sealed record MemberPaymentDetailsResponse(
    IReadOnlyList<MemberBankAccountResponse> Accounts,
    IReadOnlyList<MemberMandateResponse> Mandates);

/// <summary>Erteilt ein Online-Mandat für eine eigene Bankverbindung.</summary>
public sealed class CreateMemberMandateRequest
{
    public Guid? MemberBankAccountId { get; init; }
}
