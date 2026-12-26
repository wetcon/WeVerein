namespace WeVerein.Api.Domain;

/// <summary>Definiert einen Jahresbeitrag und die Berechnung bei unterjährigem Eintritt.</summary>
public sealed class ContributionGroup
{
    public Guid ContributionGroupId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public decimal? AnnualAmount { get; set; }
    public required string Currency { get; set; }
    public required string EntryRule { get; set; }
    public bool IsActive { get; set; }

    /// <summary>Kennzeichnet mit „Main“ einen Beitrag für den Hauptverein und mit „Group“ einen Gruppenbeitrag.</summary>
    public string Scope { get; set; } = "Main";

    /// <summary>Verweist bei Gruppenbeiträgen auf die Gruppe oder Abteilung, der der Beitrag zugeordnet ist.</summary>
    public Guid? GroupId { get; set; }

    /// <summary>Kennzeichnet einen Gruppenbeitrag, der bei der Gruppenzuordnung eines Mitglieds automatisch zugewiesen wird.</summary>
    public bool IsMandatory { get; set; }

    /// <summary>Kennzeichnet einen Beitrag unabhängig vom Geltungsbereich als Familienbeitrag.</summary>
    public bool IsFamilyContribution { get; set; }

    /// <summary>Optionale Höchstzahl erwachsener Personen in einer Familiengruppe.</summary>
    public int? MaxAdults { get; set; }

    /// <summary>Optionale Höchstzahl von Personen bis einschließlich 18 Jahren in einer Familiengruppe.</summary>
    public int? MaxPersonsUpTo18 { get; set; }

    public bool CreatedFromDfbNet { get; set; }
    public decimal? SourceAmount { get; set; }
    public string? SourceInterval { get; set; }
    public ICollection<ContributionAgeTier> AgeTiers { get; set; } = new List<ContributionAgeTier>();
}

/// <summary>Definiert einen altersabhängigen Jahresbetrag innerhalb einer Beitragsgruppe.</summary>
public sealed class ContributionAgeTier
{
    public Guid ContributionAgeTierId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid ContributionGroupId { get; set; }
    public int AgeFrom { get; set; }
    public int? AgeTo { get; set; }
    public decimal AnnualAmount { get; set; }
}

/// <summary>Beschreibt die zeitliche Zugehörigkeit eines Mitglieds zu einer Beitragsgruppe.</summary>
public sealed class ContributionGroupAssignment
{
    public Guid ContributionGroupAssignmentId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public Guid ContributionGroupId { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public decimal? AnnualAmountAtAssignment { get; set; }
    public required string EntryRuleAtAssignment { get; set; }
    public required string CurrencyAtAssignment { get; set; }
    public bool IsChange { get; set; }

    /// <summary>Kennzeichnet die Gruppe oder Abteilung, für die diese Beitragsgruppe am Mitglied gewählt wurde.</summary>
    public Guid? GroupId { get; set; }
}

/// <summary>Beschreibt einen organisationsgebundenen Zahler ohne Mitgliedschaft.</summary>
public sealed class ExternalPayer
{
    public Guid ExternalPayerId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
}

/// <summary>Ordnet einem Mitglied genau einen abweichenden internen oder externen Zahler zu.</summary>
public sealed class ContributionPayerAssignment
{
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public Guid? PayerMemberId { get; set; }
    public Guid? ExternalPayerId { get; set; }
}
