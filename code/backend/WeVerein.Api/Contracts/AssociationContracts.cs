namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt den aktuell importierten Stand der BLSV-Zuordnungsliste.</summary>
public sealed record BlsvDivisionImportResponse(
    Guid ImportId,
    string FileName,
    DateTimeOffset ImportedAt,
    int RowCount);

/// <summary>Beschreibt einen Eintrag der importierten BLSV-Zuordnungsliste.</summary>
public sealed record BlsvDivisionEntryResponse(
    Guid EntryId,
    string SportName,
    string AssociationName,
    string DivisionCode);

/// <summary>Benennt einen möglichen Treffer für eine mehrdeutige Gruppe.</summary>
public sealed record BlsvDivisionCandidateResponse(
    string SportName,
    string AssociationName,
    string DivisionCode);

/// <summary>Beschreibt den Abgleichsstatus einer Gruppe einschließlich Treffer oder Kandidaten.</summary>
public sealed record BlsvGroupAssignmentRowResponse(
    Guid GroupId,
    string GroupName,
    string? SportDivisionCode,
    string Status,
    string? MatchedSportName,
    string? MatchedAssociationName,
    string? MatchedDivisionCode,
    IReadOnlyList<BlsvDivisionCandidateResponse> Candidates,
    DateTimeOffset UpdatedAt);

/// <summary>Fasst die Anzahl der betrachteten Gruppen je Abgleichsstatus zusammen.</summary>
public sealed record BlsvAssignmentSummaryResponse(
    int GroupCount,
    int AlreadyAssigned,
    int AutoAssigned,
    int Ambiguous,
    int Unmatched,
    int ManuallyAssigned);

/// <summary>Liefert Import, Einträge, Report und Zusammenfassung der BLSV-Zuordnung.</summary>
public sealed record BlsvAssignmentResponse(
    BlsvDivisionImportResponse? Import,
    IReadOnlyList<BlsvDivisionEntryResponse> Entries,
    IReadOnlyList<BlsvGroupAssignmentRowResponse> Report,
    BlsvAssignmentSummaryResponse Summary);

/// <summary>Wählt einen Eintrag der aktuellen BLSV-Liste für eine manuelle Gruppenzuordnung.</summary>
public sealed record BlsvManualAssignmentRequest(Guid DivisionEntryId);
