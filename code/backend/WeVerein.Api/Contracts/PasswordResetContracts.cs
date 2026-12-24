using System.ComponentModel.DataAnnotations;

namespace WeVerein.Api.Contracts;

/// <summary>Enthält die E-Mail-Adresse für eine neutrale Passwort-Reset-Anforderung.</summary>
public sealed record PasswordResetRequest([param: Required, EmailAddress] string Email);

/// <summary>Enthält den einmaligen Reset-Token und das neue Passwort.</summary>
public sealed record PasswordResetConfirmRequest(
    [param: Required] string Token,
    [param: Required] string Password);
