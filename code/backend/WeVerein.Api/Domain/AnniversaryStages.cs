namespace WeVerein.Api.Domain;

/// <summary>Speichert je Organisation die Jubiläumsstufen des Jubilarenfilters der Mitgliederliste und die Schalter je Basisart.</summary>
public sealed class AnniversaryStages
{
    public Guid AnniversaryStagesId { get; set; }
    public Guid OrganizationId { get; set; }

    /// <summary>Mindestalter für Altersjubiläen; daraus werden Stufen im Abstand von fünf Jahren abgeleitet.</summary>
    public int AgeMinimum { get; set; } = 30;

    /// <summary>Steuert, ob Altersjubiläen im Jubilarenfilter angeboten und berücksichtigt werden.</summary>
    public bool AgeEnabled { get; set; } = true;

    /// <summary>Mindestmitgliedsjahre für Mitgliedschaftsjubiläen; daraus werden Stufen im Abstand von fünf Jahren abgeleitet.</summary>
    public int MembershipYearMinimum { get; set; } = 10;

    /// <summary>Steuert, ob Mitgliedschaftsjubiläen im Jubilarenfilter angeboten und berücksichtigt werden.</summary>
    public bool MembershipYearsEnabled { get; set; } = true;
}
