namespace WeVerein.Api.Domain;

/// <summary>Speichert eine wiederverwendbare Vorlage für Mitgliederstatistiken nach Altersstufen.</summary>
public sealed class MemberStatisticTemplate
{
    public Guid MemberStatisticTemplateId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string CalculationMethod { get; set; }
    public bool IncludeGenderBreakdown { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public ICollection<MemberStatisticAgeTier> AgeTiers { get; set; } = new List<MemberStatisticAgeTier>();
}

/// <summary>Definiert eine lückenlose Altersstufe einer Statistikvorlage; die letzte Stufe hat kein oberes Ende.</summary>
public sealed class MemberStatisticAgeTier
{
    public Guid MemberStatisticAgeTierId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberStatisticTemplateId { get; set; }
    public int AgeFrom { get; set; }
    public int? AgeTo { get; set; }
}

/// <summary>Speichert eine unveränderliche, aggregierte Auswertung mit Stichtag und verwendeter Vorlagendefinition.</summary>
public sealed class MemberStatisticEvaluation
{
    public Guid MemberStatisticEvaluationId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? MemberStatisticTemplateId { get; set; }
    public required string TemplateName { get; set; }
    public required string TemplateDefinition { get; set; }
    public DateOnly CutoffDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public required string Scope { get; set; }
    public required string Groups { get; set; }
    public required string Result { get; set; }
    public required string DataNotes { get; set; }
}
