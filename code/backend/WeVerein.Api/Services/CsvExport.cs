namespace WeVerein.Api.Services;

/// <summary>Schützt exportierte CSV-Werte vor Formelausführung und erhält Trennzeichen.</summary>
internal static class CsvExport
{
    /// <summary>Kodiert ein CSV-Feld und neutralisiert potenzielle Tabellenkalkulationsformeln.</summary>
    public static string Escape(string? value)
    {
        value ??= "";
        var trimmed = value.TrimStart();
        if (value.TakeWhile(char.IsWhiteSpace).Any(character => character is '\t' or '\r' or '\n') ||
            (trimmed.Length > 0 && "=+-@".Contains(trimmed[0], StringComparison.Ordinal)))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
