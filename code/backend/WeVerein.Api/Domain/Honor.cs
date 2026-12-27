namespace WeVerein.Api.Domain;

/// <summary>Beschreibt einen organisationsgebundenen Katalog-Eintrag einer Ehrung einschließlich möglicher Beitragsbefreiung.</summary>
public sealed class Honor
{
    public Guid HonorId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }

    /// <summary>Legt fest, ob die Ehrung keine, nur Hauptvereins- oder alle Beitragsforderungen befreit.</summary>
    public string FeeExemptionScope { get; set; } = "None";

    /// <summary>Steuert, ob die Ehrung neuen Mitgliedern zugeordnet werden darf.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>Ordnet einem Mitglied eine Ehrung aus dem Katalog zu und speichert optional Verleihdatum und internen Kommentar.</summary>
public sealed class MemberHonor
{
    public Guid MemberHonorId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MemberId { get; set; }
    public Guid HonorId { get; set; }
    public DateOnly? AwardedAt { get; set; }
    public string? Comment { get; set; }
}
