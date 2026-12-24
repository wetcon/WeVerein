using System.Globalization;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.RegularExpressions;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace WeVerein.Api.Services;

/// <summary>Analysiert DFBNet-CSV-Dateien ohne Speicherung oder automatische Zuordnung.</summary>
public sealed class DfbNetPreviewService(WeVereinDbContext db) : IDfbNetPreviewService
{
    private const int MaxRows = 10_000;
    private const int MaxColumns = 1_000;

    /// <summary>Prüft das CSV-Format und ermittelt passende Mitglieder, Abteilungen und Beitragsgruppen.</summary>
    public async Task<DfbNetPreviewResponse> PreviewAsync(Guid organizationId, Stream file, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(file, new UTF8Encoding(false, true), false, leaveOpen: true);
        using var parser = new TextFieldParser(reader) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(";");
        parser.TrimWhiteSpace = false;
        var header = parser.ReadFields() ?? throw new ArgumentException("Die CSV-Datei enthält keine Kopfzeile.");
        if (header.Length == 0 || header.Length > MaxColumns || header.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Die CSV-Kopfzeile ist ungültig oder enthält zu viele Spalten.");
        header[0] = header[0].TrimStart('\uFEFF');
        var names = header.Select(value => value.Trim()).ToArray();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length ||
            !new[] { "Vorname", "Nachname", "Geburtsdatum" }.All(
                name => names.Contains(name, StringComparer.OrdinalIgnoreCase)))
            throw new ArgumentException("Die DFBNet-Kopfzeile ist unvollständig oder enthält doppelte Spalten.");
        var departmentIndices = names.Select(name => Regex.Match(name, @"^Abteilung_(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .Where(match => match.Success).Select(match => match.Groups[1].Value).ToArray();
        var contributionIndices = names.Select(name => Regex.Match(name, @"^Beitragsbezeichnung_(\d+)_(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .Where(match => match.Success).Select(match => (Department: match.Groups[1].Value, Contribution: match.Groups[2].Value))
            .ToLookup(item => item.Department, item => item.Contribution);

        var allMembers = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.MemberType == "Person")
            .ToListAsync(cancellationToken);
        var members = allMembers.Where(item => !item.IsDeleted).ToArray();
        var recycleBinMembers = (await db.RecycleBinEntries.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && item.EntityType == "Member" && !item.IsPermanentlyDeleted)
            .Select(item => item.EntityId).ToListAsync(cancellationToken)).ToHashSet();
        var oldField = await DfbNetOldNumberField.GetAsync(db, organizationId, false, cancellationToken);
        var oldNumbers = allMembers.Where(item => !item.IsDeleted || recycleBinMembers.Contains(item.MemberId))
            .Select(item => (Member: item, Number: DfbNetOldNumberField.Read(item, oldField?.CustomFieldId)))
            .Where(item => item.Number is not null).ToLookup(item => item.Number!, StringComparer.Ordinal);
        var memberLookup = members.Where(item => item.BirthDate is not null && item.FirstName is not null && item.LastName is not null)
            .ToLookup(item => (item.FirstName!.Trim().ToUpperInvariant(), item.LastName!.Trim().ToUpperInvariant(), item.BirthDate!.Value));
        var departments = await db.Groups.AsNoTracking().Where(item => item.OrganizationId == organizationId && !item.IsDeleted && !item.IsMainGroup)
            .Select(item => new DfbNetMatch(item.GroupId, item.Name)).ToListAsync(cancellationToken);
        var groups = await db.ContributionGroups.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => new DfbNetMatch(item.ContributionGroupId, item.Name)).ToListAsync(cancellationToken);
        var result = new List<DfbNetMemberPreview>();
        while (!parser.EndOfData)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fields = parser.ReadFields() ?? throw new ArgumentException("Eine CSV-Zeile konnte nicht gelesen werden.");
            if (fields.Length != names.Length) throw new ArgumentException($"Zeile {result.Count + 2} enthält eine abweichende Anzahl Spalten.");
            if (result.Count >= MaxRows) throw new ArgumentException($"Die CSV-Datei darf höchstens {MaxRows} Zeilen enthalten.");
            var values = names.Select((name, index) => (name, value: fields[index].Trim()))
                .ToDictionary(item => item.name, item => item.value, StringComparer.OrdinalIgnoreCase);
            /// <summary>Liest den nichtleeren Wert einer benannten CSV-Spalte.</summary>
            string? Get(string name) => values.TryGetValue(name, out var value) && value.Length != 0 ? value : null;
            var first = Get("Vorname");
            var last = Get("Nachname");
            var birth = Get("Geburtsdatum");
            var errors = new List<string>();
            if (first is null) errors.Add("Vorname fehlt.");
            if (last is null) errors.Add("Nachname fehlt.");
            var validBirth = DateOnly.TryParseExact(birth, ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var birthDate);
            if (!validBirth) errors.Add("Geburtsdatum fehlt oder ist ungültig.");
            if (Get("Straße") is null) errors.Add("Straße fehlt.");
            if (Get("Ort") is null) errors.Add("Ort fehlt.");
            if (Get("PLZ") is null) errors.Add("Postleitzahl fehlt.");
            var matches = validBirth && first is not null && last is not null
                ? memberLookup[(first.ToUpperInvariant(), last.ToUpperInvariant(), birthDate)]
                    .Select(item => new DfbNetMatch(item.MemberId, $"{item.FirstName} {item.LastName}".Trim())).ToArray()
                : [];
            if (matches.Length > 1) errors.Add("Mehrere bestehende Mitglieder stimmen überein.");

            var foundDepartments = new List<DfbNetDepartmentPreview>();
            foreach (var index in departmentIndices)
            {
                var name = Get($"Abteilung_{index}");
                if (name is null) continue;
                var foundContributions = new List<DfbNetContributionPreview>();
                foreach (var sub in contributionIndices[index])
                {
                    var contributionName = Get($"Beitragsbezeichnung_{index}_{sub}");
                    if (contributionName is null) continue;
                    var amount = Get($"Betrag_{index}_{sub}");
                    var suggestion = SuggestAnnualAmount(amount);
                    foundContributions.Add(new DfbNetContributionPreview(
                        contributionName, Get($"Beitragsstart_{index}_{sub}"), Get($"Beitragsende_{index}_{sub}"),
                        amount, "jährlich", FindMatches(groups, contributionName)
                            .Concat(FindMatches(groups, $"{contributionName} ({name})")).DistinctBy(item => item.Id).ToArray(), suggestion));
                }
                foundDepartments.Add(new DfbNetDepartmentPreview(
                    name, Get($"Abteilungseintritt_{index}"), Get($"Abteilungsaustritt_{index}"),
                    FindMatches(departments, name), foundContributions));
            }
            var fieldIssues = ValidateFields(names, fields);
            var oldMatches = oldNumbers[Get("Mitglieds-Nr") ?? ""].Select(item => item.Member).ToArray();
            var identityMember = oldMatches.Length == 1 ? oldMatches[0] : null;
            var nameMember = matches.Length == 1 ? members.Single(item => item.MemberId == matches[0].Id) : null;
            var existingOldNumber = nameMember is null ? null : DfbNetOldNumberField.Read(nameMember, oldField?.CustomFieldId);
            var oldNumberConflict = Get("Mitglieds-Nr") is { } sourceNumber && existingOldNumber is not null &&
                !string.Equals(sourceNumber, existingOldNumber, StringComparison.Ordinal) && oldMatches.Length == 0;
            if (oldNumberConflict) errors.Add("Das namensgleiche Mitglied hat eine andere alte Mitgliedsnummer; der vorhandene Freifeldwert wird nicht überschrieben.");
            var deletedMatch = identityMember?.IsDeleted == true && validBirth && identityMember.BirthDate == birthDate &&
                string.Equals(identityMember.FirstName?.Trim(), first, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(identityMember.LastName?.Trim(), last, StringComparison.OrdinalIgnoreCase);
            var identityConflict = identityMember is not null && !deletedMatch &&
                (identityMember.IsDeleted || !matches.Any(item => item.Id == identityMember.MemberId));
            if (identityConflict) errors.Add("Die alte Mitgliedsnummer gehört zu einem Mitglied mit abweichenden Angaben; bitte prüfen.");
            if (oldMatches.Length > 1) errors.Add("Die alte Mitgliedsnummer ist bei mehreren Mitgliedern hinterlegt; bitte entscheiden Sie die Zuordnung.");
            var contributionIssues = foundDepartments.Sum(item => item.Contributions.Count(contribution => contribution.IntervalIssue is not null));
            var linkedPayer = Get("Abweichender Zahler Mitglied");
            var externalPayer = Get("Fremder Zahler");
            if (string.Equals(externalPayer, "nein", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(externalPayer, "no", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(externalPayer, "false", StringComparison.OrdinalIgnoreCase) || externalPayer == "0")
                externalPayer = null;
            var flagIsName = externalPayer is not null &&
                !new[] { "ja", "yes", "true", "wahr", "1", "extern", "external" }.Contains(externalPayer, StringComparer.OrdinalIgnoreCase);
            var payerName = linkedPayer ?? (flagIsName ? externalPayer : externalPayer is null ? null : Get("Abweichender Zahler Kontoinhaber"));
            var paysForOthers = externalPayer is not null && !flagIsName && payerName is null;
            result.Add(new DfbNetMemberPreview(result.Count + 2, Get("Mitglieds-Nr"), first, last, birth,
                payerName,
                errors, matches, foundDepartments, fields, fieldIssues, fieldIssues.Count + (matches.Length > 1 ? 1 : 0) +
                (identityConflict ? 1 : 0) + (oldNumberConflict ? 1 : 0) + (oldMatches.Length > 1 ? 1 : 0) + contributionIssues,
                identityMember?.MemberId,
                identityMember is null ? null : $"{identityMember.FirstName} {identityMember.LastName}".Trim(),
                deletedMatch,
                oldMatches.Select(item => new DfbNetOldNumberMatch(item.MemberId,
                    $"{item.FirstName} {item.LastName}".Trim(), item.IsDeleted)).ToArray(),
                PayerNameMatchesMember(payerName, first, last),
                PayerNameMatchesMember(Get("Abweichender Zahler Kontoinhaber"), first, last),
                paysForOthers));
        }
        var payerMembers = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId && !item.IsDeleted)
            .Select(item => new DfbNetMatch(item.MemberId, item.MemberType == "Person"
                ? (item.FirstName ?? "") + " " + (item.LastName ?? "") : item.CompanyName ?? "")).ToListAsync(cancellationToken);
        var externalPayers = await db.ExternalPayers.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name).Select(item => new DfbNetMatch(item.ExternalPayerId, item.Name)).ToListAsync(cancellationToken);
        return new DfbNetPreviewResponse(names, result, PayerMembers: payerMembers, ExternalPayers: externalPayers);
    }

    /// <summary>Erkennt beide eigenständigen Namensbestandteile des Mitglieds im ausdrücklich angegebenen Zahlernamen.</summary>
    private static bool PayerNameMatchesMember(string? payerName, string? firstName, string? lastName)
    {
        if (string.IsNullOrWhiteSpace(payerName) || string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
            return false;
        var normalizedName = Regex.Replace(payerName, @"\s+", " ");
        /// <summary>Findet vollständige Namensbestandteile ohne angrenzende Buchstaben oder Ziffern.</summary>
        MatchCollection Find(string part) => Regex.Matches(normalizedName,
            $@"(?:^|[^\p{{L}}\p{{N}}])(?<part>{Regex.Escape(Regex.Replace(part.Trim(), @"\s+", " "))})(?=$|[^\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        var first = Find(firstName);
        var last = Find(lastName);
        if (first.Count == 0 || last.Count == 0) return false;
        var firstStart = first[0].Groups["part"];
        var firstEnd = first[^1].Groups["part"];
        var lastStart = last[0].Groups["part"];
        var lastEnd = last[^1].Groups["part"];
        return lastEnd.Index >= firstStart.Index + firstStart.Length || firstEnd.Index >= lastStart.Index + lastStart.Length;
    }

    /// <summary>Prüft bekannte Pflichtfelder sowie klar zuordenbare Formate ohne unbekannte Werte als gültig einzustufen.</summary>
    private static IReadOnlyList<DfbNetFieldIssue> ValidateFields(string[] columns, string[] values)
    {
        var issues = new List<DfbNetFieldIssue>();
        for (var index = 0; index < columns.Length; index++)
        {
            var column = columns[index];
            var value = values[index].Trim();
            if (value.Length == 0)
            {
                if (new[] { "Vorname", "Nachname", "Geburtsdatum", "Straße", "Ort", "PLZ" }.Contains(column, StringComparer.OrdinalIgnoreCase))
                    issues.Add(new DfbNetFieldIssue(column, "Pflichtangabe fehlt."));
                continue;
            }
            var isDate = new[] { "Geburtsdatum", "Eintrittsdatum", "Gültigkeitsdatum", "Unterschriftsdatum" }.Contains(column, StringComparer.OrdinalIgnoreCase)
                || Regex.IsMatch(column, @"^(Abteilungseintritt|Abteilungsaustritt|Beitragsstart|Beitragsende|Gebucht bis)_\d+(?:_\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (isDate && !DateOnly.TryParseExact(value, ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                issues.Add(new DfbNetFieldIssue(column, "Datumsformat nicht erkannt."));
            if (Regex.IsMatch(column, @"^Betrag_\d+_\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
                !decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.GetCultureInfo("de-DE"), out _))
                issues.Add(new DfbNetFieldIssue(column, "Beitragsbetrag nicht erkannt."));
            if (column.Equals("E-Mail", StringComparison.OrdinalIgnoreCase) && !new EmailAddressAttribute().IsValid(value))
                issues.Add(new DfbNetFieldIssue(column, "E-Mail-Format nicht erkannt."));
        }
        foreach (var column in new[] { "Vorname", "Nachname", "Geburtsdatum", "Straße", "Ort", "PLZ" })
        {
            if (!columns.Contains(column, StringComparer.OrdinalIgnoreCase))
                issues.Add(new DfbNetFieldIssue(column, "Pflichtangabe fehlt."));
        }
        return issues;
    }

    /// <summary>Findet namensgleiche Datensätze, ohne eine Zuordnung zu bestätigen.</summary>
    private static DfbNetMatch[] FindMatches(IEnumerable<DfbNetMatch> candidates, string name) =>
        candidates.Where(item => string.Equals(item.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>Übernimmt einen gültigen Exportbetrag unverbindlich als Jahresbetragsvorschlag.</summary>
    private static decimal? SuggestAnnualAmount(string? amount)
    {
        if (amount is null || !decimal.TryParse(amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.GetCultureInfo("de-DE"), out var value) || value < 0)
            return null;
        return value;
    }
}
