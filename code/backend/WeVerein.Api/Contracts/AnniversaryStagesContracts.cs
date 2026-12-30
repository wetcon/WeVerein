namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt die Jubiläumsstufen je Organisation für den Jubilarenfilter der Mitgliederliste.</summary>
public sealed class AnniversaryStagesRequest
{
    public IReadOnlyList<int>? AgeStages { get; init; }
    public bool? AgeEnabled { get; init; }
    public IReadOnlyList<int>? MembershipYearStages { get; init; }
    public bool? MembershipYearsEnabled { get; init; }
}

/// <summary>Liefert die Jubiläumsstufen je Basisart mit den ausdrücklich gepflegten Stufenlisten.</summary>
public sealed record AnniversaryStagesResponse(
    bool AgeEnabled,
    IReadOnlyList<int> AgeStages,
    bool MembershipYearsEnabled,
    IReadOnlyList<int> MembershipYearStages);
