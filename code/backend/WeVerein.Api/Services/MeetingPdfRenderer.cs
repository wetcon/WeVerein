using System.Globalization;
using System.Text;
using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Erzeugt ein druckbares PDF-Dokument aus dem gespeicherten Stand einer Sitzung ohne externe Bibliothek.</summary>
public static class MeetingPdfRenderer
{
    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double Margin = 48;
    private const double BottomLimit = 64;

    /// <summary>Rendert Kopf, allgemeines Protokoll, Tagesordnungspunkte, Beschlüsse und Anlagen mit Seitenzahlen.</summary>
    public static byte[] Render(MeetingResponse meeting, string organizationName, string timeZone)
    {
        var writer = new PdfTextWriter();
        if (!string.IsNullOrWhiteSpace(organizationName))
        {
            writer.AddLine(organizationName.Trim().ToUpperInvariant(), bold: true, size: 9, leading: 13, spaceAfter: 8);
        }
        writer.AddLine(meeting.Title, bold: true, size: 18, leading: 23, spaceAfter: 10);
        var meta = new List<string>
        {
            $"Termin: {FormatDateTime(meeting.StartsAt, timeZone)} bis {FormatDateTime(meeting.EndsAt, timeZone)}",
            $"Sichtbarkeit: {VisibilityLabel(meeting.Visibility)}",
            $"Status: {StatusLabel(meeting.Status)}"
        };
        if (!string.IsNullOrWhiteSpace(meeting.LocationName)) meta.Add($"Ort: {meeting.LocationName}");
        if (meeting.PublishedAt is { } publishedAt) meta.Add($"Veröffentlicht am: {FormatDateTime(publishedAt, timeZone)}");
        if (!string.IsNullOrWhiteSpace(meeting.VideoMeetingUrl)) meta.Add($"Videomeeting: {meeting.VideoMeetingUrl}");
        foreach (var line in meta) writer.AddLine(line, size: 9, leading: 13);
        writer.AddRule();

        var agendaItems = meeting.AgendaItems ?? [];
        var resolutions = meeting.Resolutions;
        var generalResolutions = resolutions.Where(item => item.AgendaItemId is null).ToArray();
        var hasGeneral = !string.IsNullOrWhiteSpace(meeting.Minutes) || generalResolutions.Length > 0;
        if (hasGeneral)
        {
            writer.AddSection("Allgemein");
            writer.AddLine(string.IsNullOrWhiteSpace(meeting.Minutes) ? "Noch kein Eintrag." : meeting.Minutes, leading: 15);
            WriteResolutions(writer, generalResolutions);
        }
        for (var index = 0; index < agendaItems.Count; index++)
        {
            var item = agendaItems[index];
            writer.AddSection($"TOP {index + 1} · {item.Title}");
            writer.AddLine(string.IsNullOrWhiteSpace(item.Minutes) ? "Noch kein Eintrag." : item.Minutes, leading: 15);
            WriteResolutions(writer, resolutions.Where(resolution => resolution.AgendaItemId == item.AgendaItemId));
        }
        if (!hasGeneral && agendaItems.Count == 0 && resolutions.Count == 0)
        {
            writer.AddLine("Noch kein Protokoll vorhanden.", leading: 15);
        }
        if (meeting.Attachments.Count > 0)
        {
            writer.AddSection("Anlagen");
            foreach (var attachment in meeting.Attachments)
                writer.AddLine($"· {attachment.FileName}", size: 9, leading: 14);
        }
        return writer.Build();
    }

    /// <summary>Schreibt Beschlüsse eines Abschnitts mit Text und Ergebnis untereinander.</summary>
    private static void WriteResolutions(PdfTextWriter writer, IEnumerable<ResolutionResponse> resolutions)
    {
        var index = 0;
        foreach (var resolution in resolutions)
        {
            index++;
            writer.AddLine(index == 1 ? "Beschluss" : $"Beschluss {index}", bold: true, size: 10, leading: 15, spaceBefore: 4);
            writer.AddLine(resolution.Text, leading: 15);
            writer.AddLine($"Ergebnis: {resolution.Result}", bold: true, size: 9, leading: 14, spaceAfter: 4);
        }
    }

    /// <summary>Formatiert einen Zeitpunkt in der Zeitzone der Organisation deutsch.</summary>
    private static string FormatDateTime(DateTimeOffset value, string timeZone)
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
            return TimeZoneInfo.ConvertTime(value, zone).ToString("dd.MM.yyyy, HH:mm", CultureInfo.GetCultureInfo("de-DE"));
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return value.ToString("dd.MM.yyyy, HH:mm", CultureInfo.GetCultureInfo("de-DE"));
        }
    }

    /// <summary>Liefert die deutsche Bezeichnung eines Sitzungsstatus.</summary>
    private static string StatusLabel(string status) =>
        status == "Published" ? "Veröffentlicht" : status == "Archived" ? "Archiviert" : "Entwurf";

    /// <summary>Liefert die deutsche Bezeichnung der Sitzungssichtbarkeit.</summary>
    private static string VisibilityLabel(string visibility) =>
        visibility == "Public" ? "Öffentlich" : visibility == "Group" ? "Gruppenbezogen" : "Vereinsintern";

    /// <summary>Sammelt umbrochene Textzeilen auf A4-Seiten und erzeugt daraus eine gültige PDF-Datei mit Standardschriften.</summary>
    private sealed class PdfTextWriter
    {
        private readonly List<string> pages = [];
        private readonly StringBuilder current = new();
        private double y = PageHeight - Margin;

        /// <summary>Schreibt eine Textzeile mit Zeilenumbruch und legt bei Bedarf eine neue Seite an.</summary>
        public void AddLine(string text, bool bold = false, double size = 10, double leading = 14,
            double spaceBefore = 0, double spaceAfter = 2)
        {
            if (spaceBefore > 0) y -= spaceBefore;
            var lines = Wrap(text.Replace("\r\n", "\n"), size, bold, PageWidth - 2 * Margin);
            foreach (var line in lines)
            {
                if (y - leading < BottomLimit) NewPage();
                WriteText(line, Margin, y, bold, size);
                y -= leading;
            }
            y -= spaceAfter;
        }

        /// <summary>Schreibt eine Abschnittsüberschrift mit Abstand vor und nach der Zeile.</summary>
        public void AddSection(string title) =>
            AddLine(title, bold: true, size: 12, leading: 18, spaceBefore: 10, spaceAfter: 4);

        /// <summary>Zeichnet eine dünne Trennlinie unter den Sitzungskopf.</summary>
        public void AddRule()
        {
            y -= 6;
            current.AppendLine(CultureInfo.InvariantCulture, $"0.6 w {Margin:0.##} {y:0.##} m {PageWidth - Margin:0.##} {y:0.##} l S");
            y -= 10;
        }

        /// <summary>Legt nach Seitenfüllung eine neue Seite an.</summary>
        private void NewPage()
        {
            pages.Add(current.ToString());
            current.Clear();
            y = PageHeight - Margin;
        }

        /// <summary>Schreibt einen Text an eine Seitenposition in der Standardschrift Helvetica.</summary>
        private void WriteText(string text, double x, double lineY, bool bold, double size)
        {
            var font = bold ? "/F2" : "/F1";
            current.AppendLine(CultureInfo.InvariantCulture,
                $"BT {font} {size:0.##} Tf 1 0 0 1 {x:0.##} {lineY:0.##} Tm ({EscapePdfText(text)}) Tj ET");
        }

        /// <summary>Umbrückt Fließtext anhand geschätzter Helvetica-Zeichenbreiten und behält Absätze bei.</summary>
        private static List<string> Wrap(string text, double size, bool bold, double maxWidth)
        {
            var result = new List<string>();
            var factor = bold ? 1.04 : 1.0;
            foreach (var paragraph in text.Split('\n'))
            {
                if (paragraph.Length == 0)
                {
                    result.Add("");
                    continue;
                }
                var line = new StringBuilder();
                var width = 0.0;
                foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var wordWidth = Measure(word, size, factor);
                    var spaceWidth = Measure(" ", size, factor);
                    if (line.Length > 0 && width + spaceWidth + wordWidth > maxWidth)
                    {
                        result.Add(line.ToString());
                        line.Clear();
                        width = 0;
                    }
                    if (wordWidth > maxWidth)
                    {
                        if (line.Length > 0) { result.Add(line.ToString()); line.Clear(); width = 0; }
                        foreach (var character in word)
                        {
                            var charWidth = Measure(character.ToString(), size, factor);
                            if (line.Length > 0 && width + charWidth > maxWidth)
                            {
                                result.Add(line.ToString());
                                line.Clear();
                                width = 0;
                            }
                            line.Append(character);
                            width += charWidth;
                        }
                        continue;
                    }
                    if (line.Length > 0) { line.Append(' '); width += spaceWidth; }
                    line.Append(word);
                    width += wordWidth;
                }
                if (line.Length > 0 || result.Count == 0) result.Add(line.ToString());
            }
            return result;
        }

        /// <summary>Schätzt die Breite eines Textes in der Standardschrift ausreichend genau für den Zeilenumbruch.</summary>
        private static double Measure(string text, double size, double factor)
        {
            var units = 0.0;
            foreach (var character in text)
            {
                units += character switch
                {
                    'i' or 'l' or 'I' or '.' or ',' or ':' or ';' or '!' or '|' or ' ' or '\'' => 0.28,
                    'j' or 'f' or 't' or 'r' => 0.34,
                    'm' or 'w' or 'M' or 'W' => 0.85,
                    >= 'A' and <= 'Z' => 0.67,
                    >= '0' and <= '9' => 0.56,
                    _ => 0.52
                };
            }
            return units * size * factor;
        }

        /// <summary>Maskiert Text für PDF-Zeichenketten und kodiert Sonderzeichen in WinAnsi.</summary>
        private static string EscapePdfText(string text)
        {
            var builder = new StringBuilder();
            foreach (var character in text)
            {
                var code = WinAnsiCode(character);
                if (code == '(' || code == ')' || code == '\\') builder.Append('\\').Append((char)code);
                else if (code is >= 32 and <= 126) builder.Append((char)code);
                else builder.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
            }
            return builder.ToString();
        }

        /// <summary>Ordnet Zeichen der Windows-1252-Kodierung für die PDF-Standardschrift zu.</summary>
        private static int WinAnsiCode(char character) => character switch
        {
            <= (char)126 => character,
            'Ä' => 0xC4, 'Ö' => 0xD6, 'Ü' => 0xDC,
            'ä' => 0xE4, 'ö' => 0xF6, 'ü' => 0xFC, 'ß' => 0xDF,
            '€' => 0x80, '‚' => 0x82, 'ƒ' => 0x83, '„' => 0x84, '…' => 0x85,
            '†' => 0x86, '‡' => 0x87, 'ˆ' => 0x88, '‰' => 0x89, 'Š' => 0x8A,
            '‹' => 0x8B, 'Œ' => 0x8C, 'Ž' => 0x8E, '‘' => 0x91, '’' => 0x92,
            '“' => 0x93, '”' => 0x94, '•' => 0x95, '–' => 0x96, '—' => 0x97,
            '˜' => 0x98, '™' => 0x99, 'š' => 0x9A, '›' => 0x9B, 'œ' => 0x9C,
            'ž' => 0x9E, 'Ÿ' => 0x9F,
            >= (char)160 and <= (char)255 => character,
            _ => '?'
        };

        /// <summary>Setzt Seiteninhalt, Seitenzahlen, Schriftobjekte und Querverweistabelle zu einer PDF-Datei zusammen.</summary>
        public byte[] Build()
        {
            if (current.Length > 0 || pages.Count == 0)
            {
                pages.Add(current.ToString());
                current.Clear();
            }
            var regularFontId = 3;
            var boldFontId = 4;
            var pageIds = Enumerable.Range(0, pages.Count).Select(index => 5 + index * 2).ToArray();
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                $"<< /Type /Pages /Kids [{string.Join(" ", pageIds.Select(id => $"{id} 0 R"))}] /Count {pages.Count} >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"
            };
            for (var index = 0; index < pages.Count; index++)
            {
                var pageId = pageIds[index];
                var contentId = pageId + 1;
                var footer = $"BT /F1 9 Tf 1 0 0 1 {PageWidth / 2:0.##} 28 Tm (Seite {index + 1} von {pages.Count}) Tj ET\n";
                var content = pages[index] + footer;
                objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth:0.##} {PageHeight:0.##}] " +
                    $"/Resources << /Font << /F1 {regularFontId} 0 R /F2 {boldFontId} 0 R >> >> /Contents {contentId} 0 R >>");
                objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream");
            }
            using var output = new MemoryStream();
            void WriteAscii(string value)
            {
                var bytes = Encoding.ASCII.GetBytes(value);
                output.Write(bytes, 0, bytes.Length);
            }
            WriteAscii("%PDF-1.4\n");
            var offsets = new List<long>();
            for (var index = 0; index < objects.Count; index++)
            {
                offsets.Add(output.Position);
                WriteAscii($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
            }
            var xrefPosition = output.Position;
            WriteAscii($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
            foreach (var offset in offsets) WriteAscii($"{offset:D10} 00000 n \n");
            WriteAscii($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPosition}\n%%EOF\n");
            return output.ToArray();
        }
    }
}
