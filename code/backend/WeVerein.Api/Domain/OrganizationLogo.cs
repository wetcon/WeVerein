namespace WeVerein.Api.Domain;

/// <summary>Speichert das Bildkennzeichen einer Organisation zusammen mit seinem Medientyp.</summary>
public sealed class OrganizationLogo
{
    public Guid OrganizationId { get; set; }
    public required string ContentType { get; set; }
    public required byte[] ImageData { get; set; }
}
