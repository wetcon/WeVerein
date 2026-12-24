namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt eine Altersstufe einer Beitragsgruppe.</summary>
public sealed record ContributionAgeTierRequest(int? AgeFrom, int? AgeTo, decimal? AnnualAmount);

/// <summary>Gibt eine gespeicherte Altersstufe zurück.</summary>
public sealed record ContributionAgeTierResponse(int AgeFrom, int? AgeTo, decimal AnnualAmount);

/// <summary>Beschreibt eine Beitragsgruppe mit Jahresbetrag, Eintrittsregel, Geltungsbereich und optionaler Altersstaffelung.</summary>
public sealed record ContributionGroupRequest(
    string? Name,
    decimal? AnnualAmount,
    string? Currency,
    string? EntryRule,
    bool IsActive,
    IReadOnlyList<ContributionAgeTierRequest>? AgeTiers = null,
    string? Scope = null,
    bool? IsMandatory = null);

/// <summary>Gibt eine gespeicherte Beitragsgruppe einschließlich Geltungsbereich, Gruppenzuordnung und Zuordnungsart zurück.</summary>
public sealed record ContributionGroupResponse(
    Guid ContributionGroupId,
    string Name,
    decimal? AnnualAmount,
    string Currency,
    string EntryRule,
    bool IsActive,
    IReadOnlyList<ContributionAgeTierResponse>? AgeTiers = null,
    string Scope = "Main",
    Guid? GroupId = null,
    string? GroupName = null,
    bool IsMandatory = false);

/// <summary>Fordert die zusätzliche Zuordnung einer aktiven Beitragsgruppe, bei Gruppenbeiträgen mit Gruppe oder Abteilung, an.</summary>
public sealed record AssignContributionGroupRequest(Guid ContributionGroupId, Guid? GroupId = null);

/// <summary>Fordert einen Beitragsgruppenwechsel zum nächsten Kalenderjahr, bei Gruppenbeiträgen mit Gruppe oder Abteilung, an.</summary>
public sealed record ChangeContributionGroupRequest(Guid FromGroupId, Guid ToGroupId, Guid? GroupId = null);

/// <summary>Zeigt die Gültigkeit, Gruppe und den ersten berechneten Jahresbeitrag einer Zuordnung.</summary>
public sealed record ContributionAssignmentResponse(
    Guid AssignmentId,
    Guid ContributionGroupId,
    string GroupName,
    DateOnly ValidFrom,
    DateOnly? ValidUntil,
    decimal? FirstYearAmount,
    string Currency,
    Guid? DepartmentGroupId = null,
    string? DepartmentGroupName = null);

/// <summary>Beschreibt einen externen Zahler ohne Mitgliedschaft.</summary>
public sealed record ExternalPayerRequest(string? Name, string? Email, string? Phone, string? Address);

/// <summary>Gibt die nichtfinanziellen Angaben eines externen Zahlers zurück.</summary>
public sealed record ExternalPayerResponse(Guid ExternalPayerId, string Name, string? Email, string? Phone, string? Address);

/// <summary>Beschreibt die direkte Zuordnung zu einem Mitglied oder externen Zahler.</summary>
public sealed record ContributionPayerRequest(Guid? PayerMemberId, Guid? ExternalPayerId);

/// <summary>Beschreibt die aktuelle direkte Zahlendenzuordnung; leere IDs bedeuten Selbstzahlung.</summary>
public sealed record ContributionPayerResponse(Guid MemberId, Guid? PayerMemberId, Guid? ExternalPayerId);
