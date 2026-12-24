namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt ein sichtbares Feld eines Aufnahmeformulars samt Pflichtstatus und Eingabetyp.</summary>
public sealed record AdmissionFormField(string Key, string Label, bool Required, string Type = "text");

/// <summary>Enthält die konfigurierbaren Werte eines Aufnahmeformulars.</summary>
public sealed record AdmissionFormRequest(
    string? Name,
    IReadOnlyList<AdmissionFormField>? Fields,
    Guid? TargetGroupId,
    bool? IsPublished,
    Guid? ConfirmationTemplateId,
    string? FreeText = null);

/// <summary>Zeigt ein Aufnahmeformular in der Administration.</summary>
public sealed record AdmissionFormResponse(
    Guid AdmissionFormId,
    string Name,
    IReadOnlyList<AdmissionFormField> Fields,
    Guid? TargetGroupId,
    string? TargetGroupName,
    bool IsPublished,
    Guid? ConfirmationTemplateId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? FreeText = null);

/// <summary>Zeigt einen Beitrag einer im Aufnahmeformular wählbaren Abteilung.</summary>
public sealed record PublicDepartmentContributionResponse(
    Guid ContributionGroupId,
    string Name,
    decimal? AnnualAmount,
    string Currency,
    bool IsMandatory);

/// <summary>Zeigt eine im Aufnahmeformular wählbare Abteilung samt erhobener Beiträge.</summary>
public sealed record PublicDepartmentResponse(
    Guid DepartmentId,
    string Name,
    IReadOnlyList<PublicDepartmentContributionResponse> Contributions);

/// <summary>Zeigt ein veröffentlichtes Aufnahmeformular ohne interne Daten.</summary>
public sealed record PublicAdmissionFormResponse(
    Guid AdmissionFormId,
    string Name,
    string OrganizationName,
    IReadOnlyList<AdmissionFormField> Fields,
    IReadOnlyList<PublicDepartmentResponse> Departments,
    string? FreeText = null);

/// <summary>Enthält die von einer antragstellenden Person übermittelten Formularwerte.</summary>
public sealed record AdmissionSubmissionRequest(
    IReadOnlyDictionary<string, string?>? Values,
    string? IdempotencyKey);

/// <summary>Bestätigt die Annahme eines Online-Mitgliedsantrags.</summary>
public sealed record AdmissionSubmissionResponse(
    Guid AdmissionRequestId,
    string Status,
    string ConfirmationEmailStatus,
    bool AlreadySubmitted);

/// <summary>Zeigt einen eingegangenen Aufnahmeantrag in der Mitgliederverwaltung.</summary>
public sealed record AdmissionRequestResponse(
    Guid AdmissionRequestId,
    Guid? AdmissionFormId,
    string? AdmissionFormName,
    Guid? TargetGroupId,
    string? TargetGroupName,
    IReadOnlyDictionary<string, string?> MemberData,
    DateTimeOffset SubmittedAt,
    string Status,
    Guid? ReviewedBy,
    string? ReviewedByName,
    DateTimeOffset? ReviewedAt,
    string? DecisionNote,
    Guid? MemberId,
    IReadOnlyList<Guid>? DepartmentIds = null,
    IReadOnlyList<string>? DepartmentNames = null);

/// <summary>Enthält die optionale Entscheidung zu einem Aufnahmeantrag inklusive des Beitrags für den Hauptverein.</summary>
public sealed record AdmissionDecisionRequest(string? Note, DateOnly? EntryDate, Guid? MainContributionGroupId = null);
