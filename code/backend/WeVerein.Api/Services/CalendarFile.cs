using System.Text;

namespace WeVerein.Api.Services;

/// <summary>Erzeugt iCalendar-Dateien für Termineinladungen und Mitglieder-Downloads.</summary>
public static class CalendarFile
{
    /// <summary>Erzeugt einen iCalendar-Inhalt mit einem Termin und der angegebenen Methode.</summary>
    public static byte[] Build(
        Guid uid, string title, string? description, DateTimeOffset startsAt, DateTimeOffset endsAt,
        string? location, string method = "PUBLISH")
    {
        var builder = new StringBuilder();
        builder.Append("BEGIN:VCALENDAR\r\n");
        builder.Append("VERSION:2.0\r\n");
        builder.Append("PRODID:-//WeVerein//Termin//DE\r\n");
        builder.Append("CALSCALE:GREGORIAN\r\n");
        builder.Append($"METHOD:{method}\r\n");
        builder.Append("BEGIN:VEVENT\r\n");
        builder.Append($"UID:{uid}@weverein\r\n");
        builder.Append($"DTSTAMP:{DateTimeOffset.UtcNow:yyyyMMdd'T'HHmmss'Z'}\r\n");
        builder.Append($"DTSTART:{startsAt.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}\r\n");
        builder.Append($"DTEND:{endsAt.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}\r\n");
        builder.Append($"SUMMARY:{EscapeText(title)}\r\n");
        if (!string.IsNullOrWhiteSpace(description))
            builder.Append($"DESCRIPTION:{EscapeText(description)}\r\n");
        if (!string.IsNullOrWhiteSpace(location))
            builder.Append($"LOCATION:{EscapeText(location)}\r\n");
        builder.Append("STATUS:CONFIRMED\r\n");
        builder.Append("END:VEVENT\r\n");
        builder.Append("END:VCALENDAR\r\n");
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    /// <summary>Maskiert Sonderzeichen für iCalendar-Textwerte.</summary>
    public static string EscapeText(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
            .Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "\\n");

    /// <summary>Bereinigt einen Dateinamen für die Kalenderdatei.</summary>
    public static string SanitizeFileName(string? value)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', '"']).ToHashSet();
        var sanitized = new string((value ?? "").Select(character => invalid.Contains(character) ? '_' : character).ToArray()).Trim();
        return sanitized.Length == 0 ? "termin" : sanitized;
    }
}
