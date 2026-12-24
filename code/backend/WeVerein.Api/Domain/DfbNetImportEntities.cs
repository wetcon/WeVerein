namespace WeVerein.Api.Domain;

/// <summary>Verknüpft eine DFBNet-Mitgliedsnummer dauerhaft mit einem Vereinsmitglied und dessen Quelldaten.</summary>
public sealed class DfbNetImportIdentity
{
    public Guid OrganizationId { get; set; }
    public required string ExternalNumber { get; set; }
    public Guid MemberId { get; set; }
    public required string SourceData { get; set; }
}

/// <summary>Bewahrt eine unvollständige DFBNet-Zeile zur späteren Nachbearbeitung auf.</summary>
public sealed class DfbNetImportDraft
{
    public Guid DfbNetImportDraftId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string ExternalNumber { get; set; }
    public required string SourceData { get; set; }
    public required string Issues { get; set; }
}

/// <summary>Bewahrt die unveränderten Quellfelder einer übernommenen Zeile für spätere Nachbearbeitung auf.</summary>
public sealed class DfbNetImportSource
{
    public Guid DfbNetImportSourceId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public required string ExternalNumber { get; set; }
    public required string SourceData { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
}
