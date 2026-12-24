using System.ComponentModel.DataAnnotations;

namespace WeVerein.Api.Contracts;

/// <summary>Enthält den Status eines organisationsgebundenen Mitgliederzugangs.</summary>
public sealed record MemberAccessResponse(Guid MemberId, string Email, string Status);

/// <summary>Enthält das per E-Mail bestätigte Einladungstoken und das neue Passwort.</summary>
public sealed record AcceptMemberInvitationRequest([param: Required] string Token, [param: Required] string Password);

/// <summary>Enthält die Zugangsdaten eines persönlichen Mitgliederzugangs.</summary>
public sealed record MemberLoginRequest([param: Required, EmailAddress] string Email, [param: Required] string Password);

/// <summary>Zeigt ausschließlich den Namen eines Mitglieds, für das die angemeldete Person zahlt.</summary>
public sealed record MemberPayerDependentResponse(string Name);

/// <summary>Zeigt eigene Beitragszuordnungen, die direkte Zahlendenbeziehung und die Vereinskennung.</summary>
public sealed record MemberContributionOverviewResponse(
    string? PayerName,
    bool LegacyExternalPayer,
    IReadOnlyList<MemberPayerDependentResponse> Dependents,
    IReadOnlyList<MemberContributionResponse> Contributions,
    string TimeZone = "UTC",
    string? OrganizationName = null);

/// <summary>Beschreibt eine Beitragsgruppe und den Zeitraum ihrer Zuordnung.</summary>
public sealed record MemberContributionResponse(string Name, DateOnly ValidFrom, DateOnly? ValidUntil);
