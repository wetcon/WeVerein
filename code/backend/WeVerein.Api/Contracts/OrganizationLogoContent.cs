namespace WeVerein.Api.Contracts;

/// <summary>Enthält Bilddaten und Medientyp für eine Logoantwort ohne JSON-Serialisierung.</summary>
public sealed record OrganizationLogoContent(string ContentType, byte[] ImageData);
