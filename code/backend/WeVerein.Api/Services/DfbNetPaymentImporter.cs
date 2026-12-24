using System.Globalization;
using System.Text;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Übernimmt bestätigte Bank- und Mandatsangaben ohne bestehende Werte ungeprüft zu überschreiben.</summary>
internal static class DfbNetPaymentImporter
{
    /// <summary>Ordnet Bankdaten dem Zahler zu und bewahrt einen abweichenden Kontoinhaber als eigenständige Angabe.</summary>
    public static void Apply(WeVereinDbContext db, Guid organizationId, Member member,
        Dictionary<string, string> values, DfbNetPaymentDecision decision, List<string> imported, List<string> issues,
        DateOnly today)
    {
        var assignment = db.ContributionPayerAssignments.Local.SingleOrDefault(item =>
            item.OrganizationId == organizationId && item.MemberId == member.MemberId);
        var payerMemberId = assignment?.PayerMemberId ?? (assignment?.ExternalPayerId is null ? member.MemberId : (Guid?)null);
        var externalPayerId = assignment?.ExternalPayerId;
        MemberBankAccount? memberAccount = null;
        MemberBankAccount? payerAccount = null;
        if (decision.MemberBank)
            memberAccount = Account(db, organizationId, member.MemberId, null, values, "", imported, issues);
        if (decision.PayerBank)
        {
            var bankPayerMemberId = payerMemberId == member.MemberId ||
                (payerMemberId is null && externalPayerId is null) ? member.MemberId : payerMemberId;
            payerAccount = Account(db, organizationId, bankPayerMemberId,
                bankPayerMemberId == member.MemberId ? null : externalPayerId, values,
                "Abweichender Zahler ", imported, issues);
        }
        if (decision.Mandate)
            Mandate(db, organizationId, payerMemberId, externalPayerId,
                payerMemberId == member.MemberId ? payerAccount ?? memberAccount : payerAccount,
                values, imported, issues, today);
    }

    /// <summary>Übernimmt eine geprüfte IBAN für einen eindeutigen Zahler.</summary>
    private static MemberBankAccount? Account(WeVereinDbContext db, Guid organizationId,
        Guid? payerMemberId, Guid? externalPayerId, Dictionary<string, string> values, string prefix,
        List<string> imported, List<string> issues)
    {
        var rawIban = Value(values, prefix + "IBAN");
        var iban = rawIban is null ? null : string.Concat(rawIban.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
        if (iban is not null && !IsValidIban(iban))
        {
            issues.Add($"{prefix}Bankverbindung: Die IBAN ist ungültig.");
            return null;
        }
        if (iban is null)
        {
            issues.Add($"{prefix}Bankverbindung: Eine IBAN fehlt.");
            return null;
        }
        var holder = Value(values, prefix + "Kontoinhaber");
        var bic = Value(values, prefix + "BIC")?.ToUpperInvariant();
        var bank = Value(values, prefix + "Kreditinstitut");
        if (holder?.Length > 200) { issues.Add($"{prefix}Kontoinhaber: Der Wert ist zu lang."); holder = null; }
        if (bank?.Length > 200) { issues.Add($"{prefix}Kreditinstitut: Der Wert ist zu lang."); bank = null; }
        if (bic is not null && (bic.Length is not (8 or 11) ||
            bic.Take(6).Any(character => character is < 'A' or > 'Z') ||
            bic.Skip(6).Any(character => !char.IsAsciiLetterOrDigit(character))))
        { issues.Add($"{prefix}BIC: Das Format ist ungültig."); bic = null; }
        var accounts = db.MemberBankAccounts.Local.Where(item => item.OrganizationId == organizationId &&
            item.PayerMemberId == payerMemberId && item.ExternalPayerId == externalPayerId).ToArray();
        var account = accounts.SingleOrDefault(item => item.Iban == iban);
        if (account is null)
        {
            account = new MemberBankAccount { MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId,
                PayerMemberId = payerMemberId, ExternalPayerId = externalPayerId, Iban = iban };
            db.MemberBankAccounts.Add(account);
        }
        account.AccountHolder = Merge(account.AccountHolder, holder, $"{prefix}Kontoinhaber", issues);
        account.Bic = Merge(account.Bic, bic, $"{prefix}BIC", issues);
        account.BankName = Merge(account.BankName, bank, $"{prefix}Kreditinstitut", issues);
        imported.Add($"{prefix}Bankverbindung übernommen");
        return account;
    }

    /// <summary>Speichert eine Referenz beim ausgewählten Zahler und markiert unklare Mandatsdaten.</summary>
    private static void Mandate(WeVereinDbContext db, Guid organizationId, Guid? payerMemberId,
        Guid? externalPayerId, MemberBankAccount? account, Dictionary<string, string> values, List<string> imported,
        List<string> issues, DateOnly today)
    {
        var reference = Value(values, "Mandatsreferenz");
        if (reference is null || reference.Length > 200)
        { issues.Add("Mandat: Die Referenz fehlt oder ist zu lang."); return; }
        var initialIssueCount = issues.Count;
        var indicator = Value(values, "Mandatsmerkmal");
        if (indicator?.Length > 200)
        { issues.Add("Mandatsmerkmal: Der Wert ist zu lang und bleibt nur in den Quelldaten erhalten."); indicator = null; }
        var granted = ReadDate(values, "Unterschriftsdatum", issues);
        var mandate = db.DirectDebitMandates.Local.FirstOrDefault(item =>
            item.OrganizationId == organizationId && item.MandateReference == reference);
        if (mandate is not null && (mandate.PayerMemberId != payerMemberId || mandate.ExternalPayerId != externalPayerId))
        { issues.Add("Mandat: Die Referenz ist bereits einem anderen Zahler zugeordnet."); return; }
        if (mandate is null)
        {
            mandate = new DirectDebitMandate { DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId,
                PayerMemberId = payerMemberId, ExternalPayerId = externalPayerId, MandateReference = reference, Status = "Active" };
            db.DirectDebitMandates.Add(mandate);
        }
        else if (mandate.Status != "Active")
        { issues.Add("Mandat: Ein bestehendes nicht aktives Mandat wird nicht automatisch reaktiviert."); return; }
        if (account is not null && mandate.MemberBankAccountId is not null && mandate.MemberBankAccountId != account.MemberBankAccountId)
            issues.Add("Mandat: Die vorhandene Bankverbindung weicht ab und wurde nicht ersetzt.");
        else if (account is not null) mandate.MemberBankAccountId = account.MemberBankAccountId;
        mandate.GrantedAt = MergeDate(mandate.GrantedAt, granted, "Unterschriftsdatum", issues);
        mandate.ValidFrom = new DateOnly(today.Year, 1, 1);
        mandate.SourceIndicator = Merge(mandate.SourceIndicator, indicator, "Mandatsmerkmal", issues);
        var unknownIndicator = indicator is not null && !IsKnownMandateIndicator(indicator);
        if (unknownIndicator) issues.Add("Mandatsmerkmal: Der Originalwert muss fachlich geprüft werden.");
        if (mandate.MemberBankAccountId is null) issues.Add("Mandat: Eine zugeordnete Bankverbindung fehlt.");
        if (account is not null && account.Iban is null) issues.Add("Mandat: Die Bankverbindung ohne IBAN muss geprüft werden.");
        mandate.RequiresReview = mandate.RequiresReview || unknownIndicator || mandate.MemberBankAccountId is null ||
            issues.Count > initialIssueCount;
        imported.Add("Mandat mit Referenz aktiv übernommen");
    }

    /// <summary>Erkennt bekannte, eindeutig interpretierbare Mandatskennzeichen ohne Prüfhinweis.</summary>
    private static bool IsKnownMandateIndicator(string value) =>
        value.Trim().Equals("wiederkehrend", StringComparison.OrdinalIgnoreCase);

    /// <summary>Übernimmt einen nichtleeren Wert nur bei leerem oder übereinstimmendem Zielwert.</summary>
    private static string? Merge(string? current, string? incoming, string label, List<string> issues)
    {
        if (current is not null && incoming is not null && current != incoming)
            issues.Add($"{label}: Der vorhandene Wert weicht ab und wurde nicht ersetzt.");
        return current ?? incoming;
    }

    /// <summary>Übernimmt ein Datum nur bei leerem oder übereinstimmendem Zielwert.</summary>
    private static DateOnly? MergeDate(DateOnly? current, DateOnly? incoming, string label, List<string> issues)
    {
        if (current is not null && incoming is not null && current != incoming)
            issues.Add($"{label}: Das vorhandene Datum weicht ab und wurde nicht ersetzt.");
        return current ?? incoming;
    }

    /// <summary>Ermittelt ein optionales Datum und markiert unbekannte Formate.</summary>
    private static DateOnly? ReadDate(Dictionary<string, string> values, string column, List<string> issues)
    {
        var value = Value(values, column);
        if (value is null) return null;
        if (DateOnly.TryParseExact(value, ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date)) return date;
        issues.Add($"{column}: Das Datumsformat ist ungültig.");
        return null;
    }

    /// <summary>Liefert einen nichtleeren und bereinigten Quellwert.</summary>
    private static string? Value(Dictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>Prüft Grundformat und ISO-13616-Prüfziffer der normalisierten IBAN.</summary>
    internal static bool IsValidIban(string iban)
    {
        if (iban.Length is < 15 or > 34 || (iban.StartsWith("DE", StringComparison.Ordinal) &&
                (iban.Length != 22 || iban.Skip(4).Any(character => !char.IsAsciiDigit(character)))) ||
            iban.Take(2).Any(character => character is < 'A' or > 'Z') ||
            iban.Skip(2).Take(2).Any(character => character is < '0' or > '9') ||
            iban.Any(character => !char.IsAsciiLetterOrDigit(character))) return false;
        var reordered = new StringBuilder(iban[4..]).Append(iban[..4]).ToString();
        var remainder = 0;
        foreach (var character in reordered)
        {
            if (character is >= '0' and <= '9') remainder = (remainder * 10 + character - '0') % 97;
            else { var number = character - 'A' + 10; remainder = (remainder * 100 + number) % 97; }
        }
        return remainder == 1;
    }
}
