namespace WeVerein.Api.Contracts;

/// <summary>Enthält die Angaben des eigenen digitalen Mitgliedsausweises samt Vereinslogo.</summary>
public sealed record MemberCardResponse(
    string? OrganizationName,
    string? DisplayName,
    long? MemberNumber,
    bool Active,
    DateOnly? EntryDate,
    DateOnly ValidUntil,
    string? VerificationUrl,
    string? LogoDataUrl);

/// <summary>Enthält die öffentlich sichtbaren Angaben zur Prüfung eines Mitgliedsausweises.</summary>
public sealed record MembershipCardVerificationResponse(
    string? OrganizationName,
    string? DisplayName,
    long? MemberNumber,
    bool Active,
    DateOnly ValidUntil);
