namespace WeVerein.Api.Services;

/// <summary>Prüft die für alle Passwörter geltenden Mindestanforderungen.</summary>
public static class PasswordPolicy
{
    /// <summary>Erklärt die Passwortregeln für Oberfläche und Validierungsmeldungen.</summary>
    public const string Message = "Das Passwort benötigt mindestens 12 Zeichen sowie Groß-, Klein-, Ziffern- und Sonderzeichen.";

    /// <summary>Prüft Länge und Zeichenklassen eines neuen Passworts.</summary>
    public static bool IsValid(string? password) =>
        !string.IsNullOrEmpty(password) && password.Length >= 12 &&
        password.Any(char.IsUpper) && password.Any(char.IsLower) &&
        password.Any(char.IsDigit) && password.Any(character => !char.IsLetterOrDigit(character));
}
