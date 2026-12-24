namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt eine Altersstufe einer Statistikvorlage oder eines Auswertungsergebnisses.</summary>
public sealed record MemberStatisticAgeTierResponse(int AgeFrom, int? AgeTo, string Label);

/// <summary>Enthält die Eingaben einer Statistikvorlage mit Altersstufen, Berechnungsart und Geschlechteroption.</summary>
public sealed class MemberStatisticTemplateRequest
{
    public string? Name { get; init; }
    public string? CalculationMethod { get; init; }
    public bool IncludeGenderBreakdown { get; init; }
    public IReadOnlyList<MemberStatisticAgeTierRequest>? AgeTiers { get; init; }
}

/// <summary>Definiert eine Altersstufe innerhalb einer Statistikvorlage.</summary>
public sealed class MemberStatisticAgeTierRequest
{
    public int AgeFrom { get; init; }
    public int? AgeTo { get; init; }
}

/// <summary>Liefert eine Statistikvorlage mit ihren geordneten Altersstufen.</summary>
public sealed record MemberStatisticTemplateResponse(
    Guid TemplateId,
    string Name,
    string CalculationMethod,
    bool IncludeGenderBreakdown,
    IReadOnlyList<MemberStatisticAgeTierResponse> AgeTiers,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Wählt Stichtag und Gruppenumfang für eine neue Statistikauswertung.</summary>
public sealed class MemberStatisticEvaluationRequest
{
    public DateOnly? CutoffDate { get; init; }
    public string? Scope { get; init; }
    public IReadOnlyList<Guid>? GroupIds { get; init; }
}

/// <summary>Benennt eine zum Zeitpunkt der Auswertung ausgewählte Gruppe einschließlich Zustand.</summary>
public sealed record MemberStatisticGroupSnapshotResponse(Guid GroupId, string Name, bool IsActive, bool IsDeleted);

/// <summary>Speichert die zum Zeitpunkt der Auswertung verwendete Vorlagendefinition.</summary>
public sealed record MemberStatisticTemplateDefinitionResponse(
    string Name,
    string CalculationMethod,
    bool IncludeGenderBreakdown,
    IReadOnlyList<MemberStatisticAgeTierResponse> AgeTiers);

/// <summary>Enthält die Gesamtzahl und optional die Geschlechteraufteilung einer Altersstufe.</summary>
public sealed record MemberStatisticCountResponse(
    int Total,
    int Male,
    int Female,
    int Diverse,
    int Unspecified);

/// <summary>Enthält die Auswertungszeile einer Altersstufe mit ihrer Bezeichnung.</summary>
public sealed record MemberStatisticAgeRowResponse(
    int AgeFrom,
    int? AgeTo,
    string Label,
    int Total,
    int Male,
    int Female,
    int Diverse,
    int Unspecified);

/// <summary>Enthält die aggregierten Zahlen eines Gruppen- oder Gesamtergebnisses.</summary>
public sealed record MemberStatisticScopeResultResponse(
    Guid? GroupId,
    string Name,
    IReadOnlyList<MemberStatisticAgeRowResponse> AgeTiers,
    MemberStatisticCountResponse UnknownAge,
    int PersonTotal,
    int CompanyCount);

/// <summary>Enthält alle Ergebnisblöcke einer Auswertung unabhängig vom Umfang.</summary>
public sealed record MemberStatisticResultResponse(
    string Scope,
    IReadOnlyList<MemberStatisticScopeResultResponse> GroupResults,
    MemberStatisticScopeResultResponse Overall);

/// <summary>Enthält eine unveränderliche gespeicherte Statistikauswertung mit Definition, Umfang und Hinweisen.</summary>
public sealed record MemberStatisticEvaluationResponse(
    Guid EvaluationId,
    Guid? TemplateId,
    DateOnly CutoffDate,
    DateTimeOffset CreatedAt,
    string Scope,
    MemberStatisticTemplateDefinitionResponse TemplateDefinition,
    IReadOnlyList<MemberStatisticGroupSnapshotResponse> Groups,
    MemberStatisticResultResponse Result,
    IReadOnlyList<string> DataNotes);

/// <summary>Fasst eine gespeicherte Statistikauswertung für die Listenansicht zusammen.</summary>
public sealed record MemberStatisticEvaluationSummaryResponse(
    Guid EvaluationId,
    Guid? TemplateId,
    string TemplateName,
    DateOnly CutoffDate,
    DateTimeOffset CreatedAt,
    string Scope,
    IReadOnlyList<MemberStatisticGroupSnapshotResponse> Groups,
    int PersonTotal,
    int CompanyCount);

/// <summary>Beschreibt eine für die Statistik auswählbare Gruppe einschließlich Papierkorbzustand.</summary>
public sealed record MemberStatisticGroupOptionResponse(Guid GroupId, string Name, bool IsActive, bool IsDeleted);

/// <summary>Bestätigt das Löschen einer Vorlage oder Auswertung.</summary>
public sealed record MemberStatisticDeleteRequest(bool Confirmed);

/// <summary>Enthält die erzeugte CSV-Datei einer gespeicherten Statistikauswertung.</summary>
public sealed record MemberStatisticCsvFile(byte[] Content, string FileName);
