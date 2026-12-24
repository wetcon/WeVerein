using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace WeVerein.Api.Services;

/// <summary>Enthält die Gläubigerangaben für eine SEPA-Lastschriftdatei.</summary>
public sealed record SepaCreditorInfo(string Identifier, string Iban, string Name, string? Bic);

/// <summary>Enthält eine einzelne Lastschriftposition mit Mandat und Zahlerdaten.</summary>
public sealed record SepaDirectDebitTransaction(
    string EndToEndId,
    string MandateReference,
    DateOnly MandateGrantedAt,
    string AccountHolder,
    string Iban,
    decimal Amount,
    string Currency,
    string Purpose);

/// <summary>Erzeugt SEPA-Lastschriftdateien nach ISO 20022 pain.008.001.02 für Beiträge und Kursgebühren.</summary>
public static class SepaDirectDebitXmlBuilder
{
    /// <summary>Erstellt die XML-Datei mit Kopfdaten, einer Zahlungsinformation und allen Transaktionen.</summary>
    public static byte[] Build(
        string messageId,
        string paymentInfoId,
        DateOnly collectionDate,
        SepaCreditorInfo creditor,
        IReadOnlyList<SepaDirectDebitTransaction> transactions)
    {
        XNamespace ns = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.02";
        var totalAmount = transactions.Sum(item => item.Amount);
        var paymentInfo = new XElement(ns + "PmtInf",
            new XElement(ns + "PmtInfId", Truncate(paymentInfoId, 35)),
            new XElement(ns + "PmtMtd", "DD"),
            new XElement(ns + "NbOfTxs", transactions.Count.ToString(CultureInfo.InvariantCulture)),
            new XElement(ns + "CtrlSum", FormatAmount(totalAmount)),
            new XElement(ns + "PmtTpInf",
                new XElement(ns + "SvcLvl", new XElement(ns + "Cd", "SEPA")),
                new XElement(ns + "LclInstrm", new XElement(ns + "Cd", "CORE")),
                new XElement(ns + "SeqTp", "RCUR")),
            new XElement(ns + "ReqdColltnDt", collectionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XElement(ns + "Cdtr", new XElement(ns + "Nm", Truncate(creditor.Name, 70))),
            new XElement(ns + "CdtrAcct", new XElement(ns + "Id", new XElement(ns + "IBAN", creditor.Iban))));
        if (creditor.Bic is not null)
            paymentInfo.Add(new XElement(ns + "CdtrAgt",
                new XElement(ns + "FinInstnId", new XElement(ns + "BIC", creditor.Bic))));
        paymentInfo.Add(
            new XElement(ns + "ChrgBr", "SLEV"),
            new XElement(ns + "CdtrSchmeId",
                new XElement(ns + "Id",
                    new XElement(ns + "PrvtId",
                        new XElement(ns + "Othr",
                            new XElement(ns + "Id", creditor.Identifier),
                            new XElement(ns + "SchmeNm", new XElement(ns + "Prtry", "SEPA")))))));
        var index = 0;
        foreach (var transaction in transactions)
        {
            index++;
            paymentInfo.Add(new XElement(ns + "DrctDbtTxInf",
                new XElement(ns + "PmtId",
                    new XElement(ns + "EndToEndId", Truncate(transaction.EndToEndId, 35))),
                new XElement(ns + "InstdAmt",
                    new XAttribute("Ccy", transaction.Currency), FormatAmount(transaction.Amount)),
                new XElement(ns + "DrctDbtTx",
                    new XElement(ns + "MndtRltdInf",
                        new XElement(ns + "MndtId", transaction.MandateReference),
                        new XElement(ns + "DtOfSgntr",
                            transaction.MandateGrantedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))),
                new XElement(ns + "DbtrAgt",
                    new XElement(ns + "FinInstnId",
                        new XElement(ns + "Othr", new XElement(ns + "Id", "NOTPROVIDED")))),
                new XElement(ns + "Dbtr", new XElement(ns + "Nm", Truncate(transaction.AccountHolder, 70))),
                new XElement(ns + "DbtrAcct",
                    new XElement(ns + "Id",
                        new XElement(ns + "IBAN", NormalizeIban(transaction.Iban)))),
                new XElement(ns + "RmtInf", new XElement(ns + "Ustrd", Truncate(transaction.Purpose, 140)))));
        }
        var document = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(ns + "Document",
                new XElement(ns + "CstmrDrctDbtInitn",
                    new XElement(ns + "GrpHdr",
                        new XElement(ns + "MsgId", Truncate(messageId, 35)),
                        new XElement(ns + "CreDtTm", DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
                        new XElement(ns + "NbOfTxs", transactions.Count.ToString(CultureInfo.InvariantCulture)),
                        new XElement(ns + "CtrlSum", FormatAmount(totalAmount)),
                        new XElement(ns + "InitgPty", new XElement(ns + "Nm", Truncate(creditor.Name, 70)))),
                    paymentInfo)));
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true
        }))
        {
            document.Save(writer);
        }
        return stream.ToArray();
    }

    /// <summary>Entfernt Leerzeichen aus einer IBAN und schreibt sie in Großbuchstaben.</summary>
    public static string NormalizeIban(string iban) =>
        string.Concat(iban.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();

    /// <summary>Formatiert einen Betrag invariant mit zwei Nachkommastellen.</summary>
    public static string FormatAmount(decimal amount) =>
        amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Kürzt einen XML-Text auf die zulässige Länge.</summary>
    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
