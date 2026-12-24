namespace WeVerein.Api.Domain;

/// <summary>Enthält die Stammdaten und den Nummernkreis eines Vereins.</summary>
public sealed class Organization
{
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Abbreviation { get; set; }
    public string? LegalName { get; set; }
    public string? Address { get; set; }
    public string? ContactEmail { get; set; }
    public string TimeZone { get; set; } = "UTC";
    public string Language { get; set; } = "de";
    public string Settings { get; set; } = "{}";
    public long NextMemberNumber { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
}
