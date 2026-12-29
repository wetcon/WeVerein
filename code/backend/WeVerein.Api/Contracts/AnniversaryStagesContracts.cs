namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt die Jubiläumsstufen je Organisation für den Jubilarenfilter der Mitgliederliste.</summary>
public sealed class AnniversaryStagesRequest
{
    public int? AgeMinimum { get; init; }
    public bool? AgeEnabled { get; init; }
    public int? MembershipYearMinimum { get; init; }
    public bool? MembershipYearsEnabled { get; init; }
}

/// <summary>Liefert die Jubiläumsstufen je Basisart mit den abgeleiteten Stufen im Abstand von fünf Jahren.</summary>
public sealed record AnniversaryStagesResponse(
    int AgeMinimum,
    bool AgeEnabled,
    IReadOnlyList<int> AgeStages,
    int MembershipYearMinimum,
    bool MembershipYearsEnabled,
    IReadOnlyList<int> MembershipYearStages);
