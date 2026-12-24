using System.IO.Compression;
using System.Text;
using System.Xml;

namespace WeVerein.Api.Services;

/// <summary>Erzeugt einfache Excel-Dateien mit einem Tabellenblatt, dessen Zellen ausschließlich Text enthalten.</summary>
internal static class XlsxWriter
{
    private const string SpreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationshipNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypeNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>Schreibt Überschriften und Zeilen als Text, damit Kennzeichen wie „09“ ihre führende Null behalten.</summary>
    public static byte[] Write(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WritePart(archive, "[Content_Types].xml", writer =>
            {
                writer.WriteStartElement("Types", ContentTypeNamespace);
                WriteContentType(writer, "Default", "Extension", "rels",
                    "application/vnd.openxmlformats-package.relationships+xml");
                WriteContentType(writer, "Default", "Extension", "xml", "application/xml");
                WriteContentType(writer, "Override", "PartName", "/xl/workbook.xml",
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
                WriteContentType(writer, "Override", "PartName", "/xl/worksheets/sheet1.xml",
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
                writer.WriteEndElement();
            });
            WriteRelationship(archive, "_rels/.rels", "officeDocument", "xl/workbook.xml");
            WritePart(archive, "xl/workbook.xml", writer =>
            {
                writer.WriteStartElement("workbook", SpreadsheetNamespace);
                writer.WriteStartElement("sheets", SpreadsheetNamespace);
                writer.WriteStartElement("sheet", SpreadsheetNamespace);
                writer.WriteAttributeString("name", sheetName);
                writer.WriteAttributeString("sheetId", "1");
                writer.WriteAttributeString("r", "id", RelationshipNamespace, "rId1");
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteEndElement();
            });
            WriteRelationship(archive, "xl/_rels/workbook.xml.rels", "worksheet", "worksheets/sheet1.xml");
            WritePart(archive, "xl/worksheets/sheet1.xml", writer =>
            {
                writer.WriteStartElement("worksheet", SpreadsheetNamespace);
                writer.WriteStartElement("sheetData", SpreadsheetNamespace);
                var rowNumber = 1;
                WriteRow(writer, rowNumber, headers);
                foreach (var row in rows) WriteRow(writer, ++rowNumber, row);
                writer.WriteEndElement();
                writer.WriteEndElement();
            });
        }
        return buffer.ToArray();
    }

    /// <summary>Schreibt eine Tabellenzeile und lässt leere Zellen aus.</summary>
    private static void WriteRow(XmlWriter writer, int rowNumber, IReadOnlyList<string?> values)
    {
        writer.WriteStartElement("row", SpreadsheetNamespace);
        writer.WriteAttributeString("r", XmlConvert.ToString(rowNumber));
        for (var column = 0; column < values.Count; column++)
        {
            if (string.IsNullOrEmpty(values[column])) continue;
            writer.WriteStartElement("c", SpreadsheetNamespace);
            writer.WriteAttributeString("r", $"{(char)('A' + column)}{rowNumber}");
            writer.WriteAttributeString("t", "inlineStr");
            writer.WriteStartElement("is", SpreadsheetNamespace);
            writer.WriteElementString("t", SpreadsheetNamespace, RemoveInvalidCharacters(values[column]!));
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
    }

    /// <summary>Entfernt Steuerzeichen, die in XML und damit in Excel-Dateien unzulässig sind.</summary>
    private static string RemoveInvalidCharacters(string value) =>
        value.Any(char.IsControl) ? string.Concat(value.Where(character => !char.IsControl(character))) : value;

    /// <summary>Beschreibt den Inhaltstyp eines Pakettteils.</summary>
    private static void WriteContentType(XmlWriter writer, string element, string keyName, string key, string contentType)
    {
        writer.WriteStartElement(element, ContentTypeNamespace);
        writer.WriteAttributeString(keyName, key);
        writer.WriteAttributeString("ContentType", contentType);
        writer.WriteEndElement();
    }

    /// <summary>Schreibt einen Beziehungsteil mit genau einem Verweis.</summary>
    private static void WriteRelationship(ZipArchive archive, string path, string type, string target) =>
        WritePart(archive, path, writer =>
        {
            writer.WriteStartElement("Relationships", PackageRelationshipNamespace);
            writer.WriteStartElement("Relationship", PackageRelationshipNamespace);
            writer.WriteAttributeString("Id", "rId1");
            writer.WriteAttributeString("Type", $"{RelationshipNamespace}/{type}");
            writer.WriteAttributeString("Target", target);
            writer.WriteEndElement();
            writer.WriteEndElement();
        });

    /// <summary>Legt einen XML-Teil im Excel-Paket an.</summary>
    private static void WritePart(ZipArchive archive, string path, Action<XmlWriter> write)
    {
        using var stream = archive.CreateEntry(path, CompressionLevel.Optimal).Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        writer.WriteStartDocument(standalone: true);
        write(writer);
        writer.WriteEndDocument();
    }
}
