using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Group = WeVerein.Api.Domain.Group;

namespace WeVerein.Api.Services;

/// <summary>Meldet eine ungültige BLSV-Zuordnungsliste mit verständlicher Ursache.</summary>
public sealed class BlsvDivisionImportException(string message) : Exception(message);

/// <summary>Verwaltet Import, Abgleich und manuelle Zuordnung der BLSV-Zuordnungsliste.</summary>
public interface IBlsvDivisionAssignmentService
{
    /// <summary>Liefert den aktuellen Import samt Einträgen und Zuordnungsreport.</summary>
    Task<BlsvAssignmentResponse> GetAssignmentAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Importiert die CSV-Liste, gleicht aktive Gruppen ab und protokolliert das Ergebnis.</summary>
    Task<BlsvAssignmentResponse> ImportAsync(
        Guid organizationId, Guid actorId, string fileName, byte[] file, CancellationToken cancellationToken);

    /// <summary>Ordnet eine offene Gruppe manuell einem Eintrag der aktuellen Liste zu.</summary>
    Task<BlsvAssignmentResponse> AssignManualAsync(
        Guid organizationId, Guid actorId, Guid groupId, Guid divisionEntryId, CancellationToken cancellationToken);
}

/// <summary>Implementiert den normalisierten Wortabgleich zwischen Gruppen und BLSV-Sportarten.</summary>
public sealed class BlsvDivisionAssignmentService(WeVereinDbContext db) : IBlsvDivisionAssignmentService
{
    private static readonly string[] RequiredColumns =
        ["Sportart/Disziplin", "Fachsportart im Sportverband", "SFV-Nummer"];

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <inheritdoc />
    public async Task<BlsvAssignmentResponse> GetAssignmentAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var import = await db.BlsvDivisionImports.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        if (import is null) return EmptyAssignment();
        var entries = await db.BlsvDivisionEntries.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.BlsvDivisionImportId == import.BlsvDivisionImportId)
            .OrderBy(item => item.SportName).ThenBy(item => item.AssociationName).ThenBy(item => item.DivisionCode)
            .ToListAsync(cancellationToken);
        var results = await db.BlsvGroupMatchResults.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.BlsvDivisionImportId == import.BlsvDivisionImportId)
            .ToListAsync(cancellationToken);
        return await BuildAssignmentAsync(organizationId, import, entries, results, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<BlsvAssignmentResponse> ImportAsync(
        Guid organizationId, Guid actorId, string fileName, byte[] file, CancellationToken cancellationToken)
    {
        var parsed = ParseCsv(file);
        var normalizedName = string.IsNullOrWhiteSpace(fileName) ? "blsv-zuordnungsliste.csv" : Path.GetFileName(fileName.Trim());
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var previous = await db.BlsvDivisionImports
            .Where(item => item.OrganizationId == organizationId).ToListAsync(cancellationToken);
        if (previous.Count > 0)
        {
            var previousIds = previous.Select(item => item.BlsvDivisionImportId).ToArray();
            db.BlsvGroupMatchResults.RemoveRange(await db.BlsvGroupMatchResults
                .Where(item => item.OrganizationId == organizationId && previousIds.Contains(item.BlsvDivisionImportId))
                .ToListAsync(cancellationToken));
            db.BlsvDivisionEntries.RemoveRange(await db.BlsvDivisionEntries
                .Where(item => item.OrganizationId == organizationId && previousIds.Contains(item.BlsvDivisionImportId))
                .ToListAsync(cancellationToken));
            db.BlsvDivisionImports.RemoveRange(previous);
            await db.SaveChangesAsync(cancellationToken);
        }

        var import = new BlsvDivisionImport
        {
            BlsvDivisionImportId = Guid.NewGuid(),
            OrganizationId = organizationId,
            FileName = normalizedName,
            ImportedAt = now,
            ImportedBy = actorId,
            RowCount = parsed.Count
        };
        db.BlsvDivisionImports.Add(import);
        var entries = parsed.Select(item => new BlsvDivisionEntry
        {
            BlsvDivisionEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            BlsvDivisionImportId = import.BlsvDivisionImportId,
            SportName = item.SportName,
            AssociationName = item.AssociationName,
            DivisionCode = item.DivisionCode
        }).ToList();
        db.BlsvDivisionEntries.AddRange(entries);

        var groups = await db.Groups
            .Where(group => group.OrganizationId == organizationId && group.IsActive && !group.IsDeleted &&
                            !group.IsMainGroup && group.IsClubAssociationRelevant)
            .OrderBy(group => group.Name).ThenBy(group => group.GroupId)
            .ToListAsync(cancellationToken);
        var results = new List<BlsvGroupMatchResult>();
        foreach (var group in groups)
        {
            var result = MatchGroup(group, entries, import.BlsvDivisionImportId, now);
            results.Add(result);
            db.BlsvGroupMatchResults.Add(result);
            if (result.Status == "AutoAssigned")
                group.SportDivisionCode = result.MatchedDivisionCode;
        }

        var summary = Summarize(results);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "BlsvDivisionListImported",
            EntityType = "BlsvDivisionImport",
            EntityId = import.BlsvDivisionImportId,
            OccurredAt = now,
            ChangeSummary = $"BLSV-Zuordnungsliste „{normalizedName}“ mit {parsed.Count} Zeilen importiert; " +
                $"{summary.GroupCount} Gruppen betrachtet: {summary.AlreadyAssigned} bereits zugeordnet, " +
                $"{summary.AutoAssigned} automatisch zugeordnet, {summary.Ambiguous} mehrdeutig, {summary.Unmatched} nicht zugeordnet."
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return await BuildAssignmentAsync(organizationId, import, entries, results, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<BlsvAssignmentResponse> AssignManualAsync(
        Guid organizationId, Guid actorId, Guid groupId, Guid divisionEntryId, CancellationToken cancellationToken)
    {
        var group = await db.Groups.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId, cancellationToken);
        if (group is null) throw new KeyNotFoundException("Die Gruppe wurde nicht gefunden.");
        if (group.IsMainGroup)
            throw new InvalidOperationException("Die Gruppe Hauptverein kann nicht manuell zugeordnet werden.");
        if (group.IsDeleted || !group.IsActive)
            throw new InvalidOperationException("Die Gruppe ist gelöscht oder inaktiv und kann nicht zugeordnet werden.");
        if (!group.IsClubAssociationRelevant)
            throw new InvalidOperationException("Die Gruppe ist nicht für die Verbandsmeldung relevant und kann nicht zugeordnet werden.");

        var import = await db.BlsvDivisionImports
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        if (import is null) throw new InvalidOperationException("Es ist keine BLSV-Zuordnungsliste importiert.");
        var entry = await db.BlsvDivisionEntries.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.BlsvDivisionEntryId == divisionEntryId &&
            item.BlsvDivisionImportId == import.BlsvDivisionImportId, cancellationToken);
        if (entry is null) throw new KeyNotFoundException("Der gewählte Eintrag der BLSV-Liste wurde nicht gefunden.");

        var now = DateTimeOffset.UtcNow;
        var result = await db.BlsvGroupMatchResults.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.BlsvDivisionImportId == import.BlsvDivisionImportId &&
            item.GroupId == groupId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(group.SportDivisionCode) ||
            result?.Status is "AlreadyAssigned" or "AutoAssigned" or "ManuallyAssigned")
            throw new InvalidOperationException("Nur offene Gruppen können manuell zugeordnet werden.");
        if (result is null)
        {
            result = new BlsvGroupMatchResult
            {
                BlsvGroupMatchResultId = Guid.NewGuid(),
                OrganizationId = organizationId,
                BlsvDivisionImportId = import.BlsvDivisionImportId,
                GroupId = groupId,
                Status = "Unmatched"
            };
            db.BlsvGroupMatchResults.Add(result);
        }

        group.SportDivisionCode = entry.DivisionCode;
        result.Status = "ManuallyAssigned";
        result.MatchedSportName = entry.SportName;
        result.MatchedAssociationName = entry.AssociationName;
        result.MatchedDivisionCode = entry.DivisionCode;
        result.Candidates = "[]";
        result.UpdatedAt = now;
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "BlsvGroupDivisionAssigned",
            EntityType = "Group",
            EntityId = group.GroupId,
            OccurredAt = now,
            ChangeSummary = $"Gruppe „{group.Name}“ manuell der BLSV-Sparte {entry.DivisionCode} zugeordnet."
        });
        await db.SaveChangesAsync(cancellationToken);

        var entries = await db.BlsvDivisionEntries.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.BlsvDivisionImportId == import.BlsvDivisionImportId)
            .OrderBy(item => item.SportName).ThenBy(item => item.AssociationName).ThenBy(item => item.DivisionCode)
            .ToListAsync(cancellationToken);
        var results = await db.BlsvGroupMatchResults.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.BlsvDivisionImportId == import.BlsvDivisionImportId)
            .ToListAsync(cancellationToken);
        return await BuildAssignmentAsync(organizationId, import, entries, results, cancellationToken);
    }

    /// <summary>Erzeugt das Append-Ergebnis für eine Gruppe anhand der normalisierten Sportarten.</summary>
    private static BlsvGroupMatchResult MatchGroup(
        Group group, IReadOnlyList<BlsvDivisionEntry> entries, Guid importId, DateTimeOffset now)
    {
        var result = new BlsvGroupMatchResult
        {
            BlsvGroupMatchResultId = Guid.NewGuid(),
            OrganizationId = group.OrganizationId,
            BlsvDivisionImportId = importId,
            GroupId = group.GroupId,
            Status = "Unmatched",
            UpdatedAt = now
        };
        if (!string.IsNullOrWhiteSpace(group.SportDivisionCode))
        {
            result.Status = "AlreadyAssigned";
            result.MatchedDivisionCode = group.SportDivisionCode.Trim();
            return result;
        }

        var groupTokens = Tokenize(group.Name);
        var matches = new List<(BlsvDivisionEntry Entry, int Length)>();
        foreach (var entry in entries)
        {
            var normalizedSport = NormalizeName(entry.SportName);
            var sportTokens = Tokenize(entry.SportName);
            if (sportTokens.Count == 0 || !ContainsSequence(groupTokens, sportTokens)) continue;
            matches.Add((entry, normalizedSport.Length));
        }
        if (matches.Count == 0) return result;

        var longest = matches.Max(item => item.Length);
        var best = matches.Where(item => item.Length == longest).ToList();
        var codes = best.Select(item => item.Entry.DivisionCode).Distinct(StringComparer.Ordinal).ToArray();
        if (codes.Length == 1)
        {
            var selected = best.OrderBy(item => item.Entry.SportName, StringComparer.Ordinal)
                .ThenBy(item => item.Entry.AssociationName, StringComparer.Ordinal)
                .ThenBy(item => item.Entry.DivisionCode, StringComparer.Ordinal).First().Entry;
            result.Status = "AutoAssigned";
            result.MatchedSportName = selected.SportName;
            result.MatchedAssociationName = selected.AssociationName;
            result.MatchedDivisionCode = selected.DivisionCode;
            return result;
        }

        result.Status = "Ambiguous";
        result.Candidates = JsonSerializer.Serialize(best
            .Select(item => item.Entry)
            .DistinctBy(item => (item.SportName, item.AssociationName, item.DivisionCode))
            .OrderBy(item => item.SportName, StringComparer.Ordinal)
            .ThenBy(item => item.AssociationName, StringComparer.Ordinal)
            .ThenBy(item => item.DivisionCode, StringComparer.Ordinal)
            .Select(item => new BlsvDivisionCandidateResponse(item.SportName, item.AssociationName, item.DivisionCode))
            .ToArray());
        return result;
    }

    /// <summary>Prüft, ob eine Wortfolge zusammenhängend in einer anderen Wortfolge vorkommt.</summary>
    private static bool ContainsSequence(IReadOnlyList<string> haystack, IReadOnlyList<string> needle)
    {
        for (var start = 0; start <= haystack.Count - needle.Count; start++)
        {
            var equal = true;
            for (var offset = 0; offset < needle.Count; offset++)
            {
                if (haystack[start + offset] != needle[offset])
                {
                    equal = false;
                    break;
                }
            }
            if (equal) return true;
        }
        return false;
    }

    /// <summary>Normalisiert einen Namen auf Kleinschreibung, umschriebene Umlaute und einfachen Leerraum.</summary>
    private static string NormalizeName(string value)
    {
        var lower = value.Trim().ToLowerInvariant()
            .Replace("ä", "ae", StringComparison.Ordinal)
            .Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal);
        var builder = new StringBuilder(lower.Length);
        foreach (var character in lower)
        {
            if (char.IsLetterOrDigit(character)) builder.Append(character);
            else if (!char.IsWhiteSpace(character) && character != '-') builder.Append(' ');
            else builder.Append(' ');
        }
        return Whitespace.Replace(builder.ToString(), " ").Trim();
    }

    /// <summary>Zerlegt einen Namen in normalisierte Wörter; Bindestriche sind Wortgrenzen.</summary>
    private static IReadOnlyList<string> Tokenize(string value) =>
        NormalizeName(value).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Liest Import, Report und Zusammenfassung für die aktiven Gruppen der Organisation zusammen.</summary>
    private async Task<BlsvAssignmentResponse> BuildAssignmentAsync(
        Guid organizationId,
        BlsvDivisionImport import,
        IReadOnlyList<BlsvDivisionEntry> entries,
        IReadOnlyList<BlsvGroupMatchResult> results,
        CancellationToken cancellationToken)
    {
        var groups = await db.Groups.AsNoTracking()
            .Where(group => group.OrganizationId == organizationId && group.IsActive && !group.IsDeleted &&
                            !group.IsMainGroup && group.IsClubAssociationRelevant)
            .OrderBy(group => group.Name).ThenBy(group => group.GroupId)
            .ToListAsync(cancellationToken);
        var byGroup = results.ToDictionary(item => item.GroupId);
        var rows = groups.Select(group =>
        {
            if (!byGroup.TryGetValue(group.GroupId, out var result))
            {
                return new BlsvGroupAssignmentRowResponse(group.GroupId, group.Name, group.SportDivisionCode,
                    "Unmatched", null, null, null, [], import.ImportedAt);
            }
            return ToRow(group, result);
        }).ToArray();
        var summary = new BlsvAssignmentSummaryResponse(
            rows.Length,
            rows.Count(item => item.Status == "AlreadyAssigned"),
            rows.Count(item => item.Status == "AutoAssigned"),
            rows.Count(item => item.Status == "Ambiguous"),
            rows.Count(item => item.Status == "Unmatched"),
            rows.Count(item => item.Status == "ManuallyAssigned"));
        return new BlsvAssignmentResponse(
            new BlsvDivisionImportResponse(import.BlsvDivisionImportId, import.FileName, import.ImportedAt, import.RowCount),
            entries.Select(item => new BlsvDivisionEntryResponse(
                item.BlsvDivisionEntryId, item.SportName, item.AssociationName, item.DivisionCode)).ToArray(),
            rows,
            summary);
    }

    /// <summary>Wandelt ein gespeichertes Abgleichergebnis in die API-Zeile um.</summary>
    private static BlsvGroupAssignmentRowResponse ToRow(Group group, BlsvGroupMatchResult result)
    {
        IReadOnlyList<BlsvDivisionCandidateResponse> candidates;
        try
        {
            candidates = JsonSerializer.Deserialize<BlsvDivisionCandidateResponse[]>(result.Candidates) ?? [];
        }
        catch (JsonException)
        {
            candidates = [];
        }
        return new BlsvGroupAssignmentRowResponse(
            group.GroupId, group.Name, group.SportDivisionCode, result.Status,
            result.MatchedSportName, result.MatchedAssociationName, result.MatchedDivisionCode,
            candidates, result.UpdatedAt);
    }

    /// <summary>Zählt die Abgleichergebnisse je Status für die Importprotokollierung und Zusammenfassung.</summary>
    private static BlsvAssignmentSummaryResponse Summarize(IReadOnlyCollection<BlsvGroupMatchResult> results) =>
        new(results.Count,
            results.Count(item => item.Status == "AlreadyAssigned"),
            results.Count(item => item.Status == "AutoAssigned"),
            results.Count(item => item.Status == "Ambiguous"),
            results.Count(item => item.Status == "Unmatched"),
            results.Count(item => item.Status == "ManuallyAssigned"));

    /// <summary>Liefert die leere Antwort, solange noch keine Zuordnungsliste importiert wurde.</summary>
    private static BlsvAssignmentResponse EmptyAssignment() =>
        new(null, [], [], new BlsvAssignmentSummaryResponse(0, 0, 0, 0, 0, 0));

    /// <summary>Liest und validiert die Semikolon-getrennte CSV-Datei vollständig, bevor Daten geändert werden.</summary>
    private static List<ParsedEntry> ParseCsv(byte[] file)
    {
        string text;
        try
        {
            var encoding = new UTF8Encoding(false, true);
            text = encoding.GetString(file);
        }
        catch (DecoderFallbackException)
        {
            throw new BlsvDivisionImportException("Die Datei ist keine gültige UTF-8-CSV.");
        }
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        var rows = ParseRows(text);
        if (rows.Count == 0) throw new BlsvDivisionImportException("Die CSV-Datei enthält keine Kopfzeile.");
        var header = rows[0];
        var headerIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < header.Fields.Count; index++)
        {
            var name = header.Fields[index].Trim();
            if (name.Length > 0 && !headerIndex.ContainsKey(name)) headerIndex[name] = index;
        }
        var missing = RequiredColumns.Where(column => !headerIndex.ContainsKey(column)).ToArray();
        if (missing.Length > 0)
            throw new BlsvDivisionImportException(
                $"Pflichtspalte fehlt: {string.Join(", ", missing.Select(column => $"„{column}“"))}.");

        var entries = new List<ParsedEntry>();
        var errors = new List<string>();
        foreach (var row in rows.Skip(1))
        {
            if (row.Fields.All(string.IsNullOrWhiteSpace)) continue;
            var sport = Field(row, headerIndex["Sportart/Disziplin"]).Trim();
            var association = Field(row, headerIndex["Fachsportart im Sportverband"]).Trim();
            var rawCode = Field(row, headerIndex["SFV-Nummer"]).Trim();
            var rowErrors = new List<string>();
            if (sport.Length == 0) rowErrors.Add("„Sportart/Disziplin“ ist leer");
            if (association.Length == 0) rowErrors.Add("„Fachsportart im Sportverband“ ist leer");
            if (!Regex.IsMatch(rawCode, @"^\d{1,2}$", RegexOptions.CultureInvariant))
                rowErrors.Add("„SFV-Nummer“ ist nicht numerisch oder mehr als zweistellig");
            if (rowErrors.Count > 0)
            {
                errors.Add($"Zeile {row.LineNumber}: {string.Join("; ", rowErrors)}.");
                continue;
            }
            entries.Add(new ParsedEntry(sport, association, rawCode.PadLeft(2, '0')));
        }
        if (errors.Count > 0)
            throw new BlsvDivisionImportException($"Die CSV-Datei enthält ungültige Zeilen: {string.Join(" ", errors)}");
        if (entries.Count == 0)
            throw new BlsvDivisionImportException("Die CSV-Datei enthält keine Sportarten.");
        return entries;
    }

    /// <summary>Liest ein Feld einer CSV-Zeile oder einen leeren Text bei fehlender Spalte.</summary>
    private static string Field(ParsedRow row, int index) => index < row.Fields.Count ? row.Fields[index] : "";

    /// <summary>Zerlegt CSV-Text unter Beachtung von Anführungszeichen und Zeilenumbrüchen in Zeilen mit Startzeilennummern.</summary>
    private static List<ParsedRow> ParseRows(string text)
    {
        var rows = new List<ParsedRow>();
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var rowStartLine = 1;
        var fieldStarted = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (inQuotes)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"')
                    {
                        current.Append('"');
                        index++;
                    }
                    else inQuotes = false;
                }
                else
                {
                    if (character == '\n') line++;
                    current.Append(character);
                }
                continue;
            }
            if (character == '"' && !fieldStarted && current.Length == 0)
            {
                inQuotes = true;
                fieldStarted = true;
                continue;
            }
            if (character == ';')
            {
                fields.Add(current.ToString());
                current.Clear();
                fieldStarted = false;
                continue;
            }
            if (character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
                fields.Add(current.ToString());
                current.Clear();
                if (fields.Count > 1 || fields[0].Length > 0)
                    rows.Add(new ParsedRow(rowStartLine, fields.ToArray()));
                fields.Clear();
                line++;
                rowStartLine = line;
                fieldStarted = false;
                continue;
            }
            current.Append(character);
            fieldStarted = true;
        }
        if (inQuotes) throw new BlsvDivisionImportException("Die CSV-Datei enthält ein nicht geschlossenes Anführungszeichen.");
        if (current.Length > 0 || fields.Count > 0)
        {
            fields.Add(current.ToString());
            if (fields.Count > 1 || fields[0].Length > 0)
                rows.Add(new ParsedRow(rowStartLine, fields.ToArray()));
        }
        return rows;
    }

    /// <summary>Enthält eine gelesene CSV-Zeile mit ihrer ursprünglichen Zeilennummer.</summary>
    private sealed record ParsedRow(int LineNumber, IReadOnlyList<string> Fields);

    /// <summary>Enthält einen validierten Eintrag der BLSV-Zuordnungsliste.</summary>
    private sealed record ParsedEntry(string SportName, string AssociationName, string DivisionCode);
}
