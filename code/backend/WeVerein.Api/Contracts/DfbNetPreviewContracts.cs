namespace WeVerein.Api.Contracts;

/// <summary>Zeigt einen möglichen bestehenden Datensatz für eine manuelle Zuordnung.</summary>
public sealed record DfbNetMatch(Guid Id, string Name);

/// <summary>Beschreibt einen gefundenen Beitrag und mögliche bestehende Beitragsgruppen.</summary>
public sealed record DfbNetContributionPreview(
    string Name, string? Start, string? End, string? Amount, string? Interval,
    IReadOnlyList<DfbNetMatch> Matches, decimal? AnnualAmountSuggestion = null, string? IntervalIssue = null);

/// <summary>Beschreibt eine Abteilung, ihre Zeiträume und gefundenen Beiträge.</summary>
public sealed record DfbNetDepartmentPreview(
    string Name, string? Start, string? End, IReadOnlyList<DfbNetMatch> Matches,
    IReadOnlyList<DfbNetContributionPreview> Contributions);

/// <summary>Beschreibt einen erkannten Format- oder Pflichtfeldfehler einer Quellspalte.</summary>
public sealed record DfbNetFieldIssue(string Column, string Message);

/// <summary>Beschreibt ein Mitglied mit übereinstimmender alter Nummer und seinem Papierkorbstatus.</summary>
public sealed record DfbNetOldNumberMatch(Guid Id, string Name, bool InRecycleBin);

/// <summary>Zeigt eine importierte Zeile einschließlich Vorschlägen und Pflichtfeldfehlern.</summary>
public sealed record DfbNetMemberPreview(
    int Row, string? ExternalNumber, string? FirstName, string? LastName, string? BirthDate,
    string? Payer, IReadOnlyList<string> Errors, IReadOnlyList<DfbNetMatch> Matches,
    IReadOnlyList<DfbNetDepartmentPreview> Departments, IReadOnlyList<string> SourceValues,
    IReadOnlyList<DfbNetFieldIssue> FieldIssues, int ProblemCount, Guid? IdentityMemberId = null, string? IdentityMemberName = null,
    bool IdentityMemberInRecycleBin = false, IReadOnlyList<DfbNetOldNumberMatch>? OldNumberMatches = null,
    bool PayerIsSelf = false, bool PayerHolderIsSelf = false, bool PaysForOthers = false);

/// <summary>Enthält ausschließlich die erkannte Vorschau, ohne Daten zu speichern.</summary>
public sealed record DfbNetPreviewResponse(IReadOnlyList<string> Columns, IReadOnlyList<DfbNetMemberPreview> Members, string? Revision = null,
    IReadOnlyList<DfbNetMatch>? PayerMembers = null, IReadOnlyList<DfbNetMatch>? ExternalPayers = null);

/// <summary>Legt die bestätigte Mitgliederzuordnung und Auswahl einzelner Beiträge einer CSV-Zeile fest.</summary>
public sealed record DfbNetMemberDecision(int Row, string MemberChoice, IReadOnlyList<DfbNetContributionDecision> Contributions,
    IReadOnlyList<DfbNetDepartmentDecision>? Departments = null, DfbNetPayerDecision? Payer = null,
    DfbNetPaymentDecision? Payment = null, bool RestoreMember = false);

/// <summary>Enthält eine ausdrücklich bestätigte Zahlerauswahl und gegebenenfalls den Namen eines neuen externen Zahlers.</summary>
public sealed record DfbNetPayerDecision(string Choice, string? ExternalName = null);

/// <summary>Bestätigt die getrennte Übernahme von Mitgliedsbankdaten, Zahlerbankdaten und Mandat.</summary>
public sealed record DfbNetPaymentDecision(bool MemberBank, bool PayerBank, bool Mandate);

/// <summary>Legt das bestätigte Ziel und die Auswahl eines zukünftigen Abteilungszeitraums fest.</summary>
public sealed record DfbNetDepartmentDecision(int DepartmentIndex, string GroupChoice, bool IncludeFuture);

/// <summary>Legt die bestätigte Zielgruppe und Auswahl eines einzelnen Beitrags fest.</summary>
public sealed record DfbNetContributionDecision(int DepartmentIndex, int ContributionIndex, string GroupChoice, bool IncludeFuture);

/// <summary>Bezeichnet die gespeicherte Entwurfsfassung, aus der die Vorschau erstellt wurde.</summary>
public sealed record DfbNetDraftReference(Guid Id, string Version);

/// <summary>Enthält die geprüfte Vorschauversion und die ausdrücklich bestätigten Entscheidungen.</summary>
public sealed record DfbNetImportRequest(string Revision, IReadOnlyList<DfbNetMemberDecision> Members, DfbNetDraftReference? Draft = null);

/// <summary>Zeigt übernommene Daten und offene Punkte für eine CSV-Zeile.</summary>
public sealed record DfbNetImportMemberResult(int Row, Guid? MemberId, IReadOnlyList<string> Imported, IReadOnlyList<string> Issues);

/// <summary>Fasst eine bestätigte Übernahme und ihre Zeilenergebnisse zusammen.</summary>
public sealed record DfbNetImportResponse(int ImportedMembers, int ErrorCount, IReadOnlyList<DfbNetImportMemberResult> Members);
