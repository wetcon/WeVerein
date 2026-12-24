namespace WeVerein.Api.Services;

/// <summary>Teilt importierte Ehrungen anhand der unterstützten Trennzeichen in Freitexte auf.</summary>
internal static class ImportedHonors
{
    /// <summary>Entfernt Leerzeichen und leere Einträge aus einem CSV-Feld mit Ehrungen.</summary>
    public static string[] Parse(string? value) =>
        (value ?? "").Split([';', '\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
