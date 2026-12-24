namespace WeVerein.Api.Domain;

/// <summary>Speichert die konfigurierbaren Felder und den Veröffentlichungsstatus eines Online-Aufnahmeformulars.</summary>
public sealed class AdmissionForm
{
    public Guid AdmissionFormId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string Fields { get; set; } = "[]";
    public string? FreeText { get; set; }
    public Guid? TargetGroupId { get; set; }
    public bool IsPublished { get; set; }
    public Guid? ConfirmationTemplateId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Dokumentiert einen online eingereichten Mitgliedsantrag samt Entscheidung und angelegtem Mitglied.</summary>
public sealed class AdmissionRequest
{
    public Guid AdmissionRequestId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? AdmissionFormId { get; set; }
    public Guid? TargetGroupId { get; set; }

    /// <summary>Speichert die bei der Einreichung gewählten Abteilungen als JSON-Liste von Gruppenkennungen.</summary>
    public string DepartmentIds { get; set; } = "[]";

    public string MemberData { get; set; } = "{}";
    public DateTimeOffset SubmittedAt { get; set; }
    public required string Status { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? DecisionNote { get; set; }
    public Guid? MemberId { get; set; }
    public string? SubmissionKey { get; set; }
}
