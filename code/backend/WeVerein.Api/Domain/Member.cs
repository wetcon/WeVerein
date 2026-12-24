namespace WeVerein.Api.Domain;

/// <summary>Repräsentiert ein Mitglied und die organisationsgebundenen Stammdaten.</summary>
public sealed class Member
{
    public Guid MemberId { get; set; }
    public Guid OrganizationId { get; set; }
    public long? MemberNumber { get; set; }
    public required string MemberType { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? CompanyName { get; set; }
    public DateOnly? BirthDate { get; set; }

    /// <summary>Enthält das Geschlecht einer Person als m, w oder d; ohne Angabe ist der Wert null.</summary>
    public string? Gender { get; set; }

    public MemberAddress? Address { get; set; }
    public string? PrimaryEmail { get; set; }
    public string? Phone { get; set; }
    public string? Mobile { get; set; }
    public DateOnly? EntryDate { get; set; }
    public DateOnly? ExitDate { get; set; }
    public required string Status { get; set; }
    public string CustomFieldValues { get; set; } = "{}";
    public string Honors { get; set; } = "[]";
    public string GroupIds { get; set; } = "[]";
    public bool PaysForOthers { get; set; }

    /// <summary>Kennzeichnet ein Mitglied ohne Bankverbindung, für das kein Lastschrifteinzug erfolgen darf.</summary>
    public bool HasNoBankAccount { get; set; }

    /// <summary>Steuert die Einwilligung in freiwillige E-Mail-Kommunikation (Unknown, Granted, Revoked).</summary>
    public string EmailConsentStatus { get; set; } = "Unknown";

    /// <summary>Legt fest, ob das Mitglied automatisierte Anlassnachrichten erhalten möchte.</summary>
    public bool AutomatedEmailsEnabled { get; set; }

    public bool IsDeleted { get; set; }
    public ICollection<Membership> Memberships { get; set; } = new List<Membership>();
}

/// <summary>Enthält die getrennt verwalteten Adressbestandteile eines Mitgliederprofils.</summary>
public sealed class MemberAddress
{
    /// <summary>Enthält die Straßen- und Hausnummerangabe.</summary>
    public string? Street { get; set; }

    /// <summary>Enthält den Ort der Adresse.</summary>
    public string? City { get; set; }

    /// <summary>Enthält die Postleitzahl der Adresse.</summary>
    public string? PostalCode { get; set; }
}
