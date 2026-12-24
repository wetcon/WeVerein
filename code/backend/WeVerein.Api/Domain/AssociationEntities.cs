namespace WeVerein.Api.Domain;

/// <summary>Speichert den aktuellen Import der BLSV-Zuordnungsliste einer Organisation.</summary>
public sealed class BlsvDivisionImport
{
    public Guid BlsvDivisionImportId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string FileName { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public Guid ImportedBy { get; set; }
    public int RowCount { get; set; }
}

/// <summary>Bezeichne eine importierte Sportart der BLSV-Zuordnungsliste mit Fachsportart und Spartenkennzeichen.</summary>
public sealed class BlsvDivisionEntry
{
    public Guid BlsvDivisionEntryId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid BlsvDivisionImportId { get; set; }
    public required string SportName { get; set; }
    public required string AssociationName { get; set; }
    public required string DivisionCode { get; set; }
}

/// <summary>Hält das Ergebnis des Abgleichs einer Gruppe mit der importierten BLSV-Liste fest.</summary>
public sealed class BlsvGroupMatchResult
{
    public Guid BlsvGroupMatchResultId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid BlsvDivisionImportId { get; set; }
    public Guid GroupId { get; set; }
    public required string Status { get; set; }
    public string? MatchedSportName { get; set; }
    public string? MatchedAssociationName { get; set; }
    public string? MatchedDivisionCode { get; set; }
    public string Candidates { get; set; } = "[]";
    public DateTimeOffset UpdatedAt { get; set; }
}
