namespace WeVerein.Api.Domain;

/// <summary>Speichert je Organisation die Jubiläumsstufen des Jubilarenfilters der Mitgliederliste und die Schalter je Basisart.</summary>
public sealed class AnniversaryStages
{
    /// <summary>Enthält die standardmäßigen Altersstufen als JSON-Liste im Abstand von fünf Jahren ab 30.</summary>
    public const string DefaultAgeStagesJson = "[30,35,40,45,50,55,60,65,70,75,80,85,90,95,100,105,110,115,120,125,130,135,140,145,150]";

    /// <summary>Enthält die standardmäßigen Mitgliedschaftsstufen als JSON-Liste im Abstand von fünf Jahren ab 10.</summary>
    public const string DefaultMembershipYearStagesJson = "[10,15,20,25,30,35,40,45,50,55,60,65,70,75,80,85,90,95,100]";

    public Guid AnniversaryStagesId { get; set; }
    public Guid OrganizationId { get; set; }

    /// <summary>Speichert die ausdrücklich gepflegten Altersjubiläumsjahre als JSON-Liste.</summary>
    public string AgeStages { get; set; } = DefaultAgeStagesJson;

    /// <summary>Steuert, ob Altersjubiläen im Jubilarenfilter angeboten und berücksichtigt werden.</summary>
    public bool AgeEnabled { get; set; } = true;

    /// <summary>Speichert die ausdrücklich gepflegten Mitgliedschaftsjubiläumsjahre als JSON-Liste.</summary>
    public string MembershipYearStages { get; set; } = DefaultMembershipYearStagesJson;

    /// <summary>Steuert, ob Mitgliedschaftsjubiläen im Jubilarenfilter angeboten und berücksichtigt werden.</summary>
    public bool MembershipYearsEnabled { get; set; } = true;
}
