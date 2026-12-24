using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Statistikvorlagen, unveränderliche Auswertungen, CSV-Export und Löschungen.</summary>
public interface IMemberStatisticService
{
    /// <summary>Listet alle Statistikvorlagen der Organisation mit ihren Altersstufen.</summary>
    Task<IReadOnlyList<MemberStatisticTemplateResponse>> ListTemplatesAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Legt eine validierte Statistikvorlage an und protokolliert sie.</summary>
    Task<MemberStatisticTemplateResponse> CreateTemplateAsync(
        Guid organizationId, Guid actorId, MemberStatisticTemplateRequest request, CancellationToken cancellationToken);

    /// <summary>Aktualisiert eine Statistikvorlage, ohne gespeicherte Auswertungen zu verändern.</summary>
    Task<MemberStatisticTemplateResponse?> UpdateTemplateAsync(
        Guid organizationId, Guid actorId, Guid templateId, MemberStatisticTemplateRequest request, CancellationToken cancellationToken);

    /// <summary>Löscht eine Statistikvorlage und lässt gespeicherte Auswertungen bestehen.</summary>
    Task<bool> DeleteTemplateAsync(Guid organizationId, Guid actorId, Guid templateId, CancellationToken cancellationToken);

    /// <summary>Liefert die auswählbaren Gruppen einschließlich inaktiver und im Papierkorb vorhandener Gruppen.</summary>
    Task<IReadOnlyList<MemberStatisticGroupOptionResponse>> ListGroupsAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Listet gespeicherte Auswertungen mit ihren Eckdaten.</summary>
    Task<IReadOnlyList<MemberStatisticEvaluationSummaryResponse>> ListEvaluationsAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Liefert eine gespeicherte Auswertung mit Ergebniszahlen, Definition und Hinweisen.</summary>
    Task<MemberStatisticEvaluationResponse?> GetEvaluationAsync(Guid organizationId, Guid evaluationId, CancellationToken cancellationToken);

    /// <summary>Führt eine Vorlage für Stichtag und Gruppenumfang aus und speichert das unveränderliche Ergebnis.</summary>
    Task<MemberStatisticEvaluationResponse> ExecuteAsync(
        Guid organizationId, Guid actorId, Guid templateId, MemberStatisticEvaluationRequest request, CancellationToken cancellationToken);

    /// <summary>Löscht eine gespeicherte Auswertung unabhängig von ihrer Vorlage.</summary>
    Task<bool> DeleteEvaluationAsync(Guid organizationId, Guid actorId, Guid evaluationId, CancellationToken cancellationToken);

    /// <summary>Erzeugt eine UTF-8-CSV-Datei mit denselben Ergebniszahlen wie die Tabellenansicht.</summary>
    Task<MemberStatisticCsvFile?> ExportCsvAsync(Guid organizationId, Guid evaluationId, CancellationToken cancellationToken);
}

/// <summary>Berechnet und speichert Mitgliederstatistiken nach Altersstufen und Gruppen.</summary>
public sealed class MemberStatisticService(WeVereinDbContext db) : IMemberStatisticService
{
    /// <summary>Erlaubte Berechnungsarten für das Alter am Stichtag.</summary>
    public const string CompletedAgeMethod = "CompletedAge";
    /// <summary>Erlaubte Berechnungsart als Differenz der Jahre.</summary>
    public const string YearDifferenceMethod = "YearDifference";

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemberStatisticTemplateResponse>> ListTemplatesAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var templates = await db.MemberStatisticTemplates.AsNoTracking()
            .Include(item => item.AgeTiers)
            .Where(item => item.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        return templates.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.CreatedAt).Select(ToResponse).ToArray();
    }

    /// <inheritdoc />
    public async Task<MemberStatisticTemplateResponse> CreateTemplateAsync(
        Guid organizationId, Guid actorId, MemberStatisticTemplateRequest request, CancellationToken cancellationToken)
    {
        var validated = ValidateTemplate(request);
        var now = DateTimeOffset.UtcNow;
        var template = new MemberStatisticTemplate
        {
            MemberStatisticTemplateId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = validated.Name,
            CalculationMethod = validated.CalculationMethod,
            IncludeGenderBreakdown = validated.IncludeGenderBreakdown,
            CreatedAt = now,
            UpdatedAt = now,
            AgeTiers = validated.AgeTiers.Select(item => new MemberStatisticAgeTier
            {
                MemberStatisticAgeTierId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AgeFrom = item.AgeFrom,
                AgeTo = item.AgeTo
            }).ToList()
        };
        db.MemberStatisticTemplates.Add(template);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "MemberStatisticTemplateCreated",
            EntityType = "MemberStatisticTemplate",
            EntityId = template.MemberStatisticTemplateId,
            OccurredAt = now,
            ChangeSummary = $"Statistikvorlage „{template.Name}“ angelegt."
        });
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(template);
    }

    /// <inheritdoc />
    public async Task<MemberStatisticTemplateResponse?> UpdateTemplateAsync(
        Guid organizationId, Guid actorId, Guid templateId, MemberStatisticTemplateRequest request, CancellationToken cancellationToken)
    {
        var validated = ValidateTemplate(request);
        var template = await db.MemberStatisticTemplates
            .Include(item => item.AgeTiers)
            .SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberStatisticTemplateId == templateId, cancellationToken);
        if (template is null) return null;
        template.Name = validated.Name;
        template.CalculationMethod = validated.CalculationMethod;
        template.IncludeGenderBreakdown = validated.IncludeGenderBreakdown;
        template.UpdatedAt = DateTimeOffset.UtcNow;
        db.MemberStatisticAgeTiers.RemoveRange(template.AgeTiers);
        template.AgeTiers = validated.AgeTiers.Select(item => new MemberStatisticAgeTier
        {
            MemberStatisticAgeTierId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberStatisticTemplateId = template.MemberStatisticTemplateId,
            AgeFrom = item.AgeFrom,
            AgeTo = item.AgeTo
        }).ToList();
        foreach (var tier in template.AgeTiers) db.MemberStatisticAgeTiers.Add(tier);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "MemberStatisticTemplateUpdated",
            EntityType = "MemberStatisticTemplate",
            EntityId = template.MemberStatisticTemplateId,
            OccurredAt = template.UpdatedAt,
            ChangeSummary = $"Statistikvorlage „{template.Name}“ geändert."
        });
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(template);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteTemplateAsync(
        Guid organizationId, Guid actorId, Guid templateId, CancellationToken cancellationToken)
    {
        var template = await db.MemberStatisticTemplates
            .Include(item => item.AgeTiers)
            .SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberStatisticTemplateId == templateId, cancellationToken);
        if (template is null) return false;
        var evaluations = await db.MemberStatisticEvaluations
            .Where(item => item.OrganizationId == organizationId && item.MemberStatisticTemplateId == templateId)
            .ToListAsync(cancellationToken);
        foreach (var evaluation in evaluations) evaluation.MemberStatisticTemplateId = null;
        db.MemberStatisticAgeTiers.RemoveRange(template.AgeTiers);
        db.MemberStatisticTemplates.Remove(template);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "MemberStatisticTemplateDeleted",
            EntityType = "MemberStatisticTemplate",
            EntityId = templateId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = $"Statistikvorlage „{template.Name}“ gelöscht; {evaluations.Count} gespeicherte Auswertung(en) blieben erhalten."
        });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemberStatisticGroupOptionResponse>> ListGroupsAsync(
        Guid organizationId, CancellationToken cancellationToken) =>
        (await db.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && !item.IsMainGroup)
            .OrderBy(item => item.Name).ThenBy(item => item.GroupId)
            .Select(item => new MemberStatisticGroupOptionResponse(item.GroupId, item.Name, item.IsActive, item.IsDeleted))
            .ToListAsync(cancellationToken));

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemberStatisticEvaluationSummaryResponse>> ListEvaluationsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var evaluations = await db.MemberStatisticEvaluations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.MemberStatisticEvaluationId)
            .ToListAsync(cancellationToken);
        return evaluations.Select(item =>
        {
            var response = ToResponse(item);
            return new MemberStatisticEvaluationSummaryResponse(
                response.EvaluationId, response.TemplateId, response.TemplateDefinition.Name,
                response.CutoffDate, response.CreatedAt, response.Scope, response.Groups,
                response.Result.Overall.PersonTotal, response.Result.Overall.CompanyCount);
        }).ToArray();
    }

    /// <inheritdoc />
    public async Task<MemberStatisticEvaluationResponse?> GetEvaluationAsync(
        Guid organizationId, Guid evaluationId, CancellationToken cancellationToken)
    {
        var evaluation = await db.MemberStatisticEvaluations.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberStatisticEvaluationId == evaluationId, cancellationToken);
        return evaluation is null ? null : ToResponse(evaluation);
    }

    /// <inheritdoc />
    public async Task<MemberStatisticEvaluationResponse> ExecuteAsync(
        Guid organizationId, Guid actorId, Guid templateId, MemberStatisticEvaluationRequest request, CancellationToken cancellationToken)
    {
        var template = await db.MemberStatisticTemplates.AsNoTracking()
            .Include(item => item.AgeTiers)
            .SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberStatisticTemplateId == templateId, cancellationToken)
            ?? throw new KeyNotFoundException("Die Statistikvorlage wurde nicht gefunden.");
        if (request.CutoffDate is not { } cutoff)
            throw new ArgumentException("Bitte geben Sie einen Stichtag an.");
        var today = await LocalTodayAsync(organizationId, cancellationToken);
        if (cutoff > today)
            throw new ArgumentException("Der Stichtag darf nicht in der Zukunft liegen.");
        var scope = request.Scope?.Trim();
        if (scope is not ("Club" or "Groups"))
            throw new ArgumentException("Bitte wählen Sie den Gesamtverein oder eine Auswahl von Gruppen.");
        var tiers = template.AgeTiers.OrderBy(item => item.AgeFrom)
            .Select(item => new MemberStatisticAgeTierResponse(item.AgeFrom, item.AgeTo, TierLabel(item.AgeFrom, item.AgeTo)))
            .ToArray();
        var definition = new MemberStatisticTemplateDefinitionResponse(
            template.Name, template.CalculationMethod, template.IncludeGenderBreakdown, tiers);
        var notes = new List<string>
        {
            "Historische Auswertungen beruhen auf den heute gespeicherten Zeiträumen und Stammdaten; frühere, nicht mehr vorhandene Zuordnungen können fehlen.",
            "Endgültig gelöschte Mitglieder, Gruppen oder Zuordnungen stehen neuen Berechnungen nicht mehr zur Verfügung."
        };

        MemberStatisticResultResponse result;
        IReadOnlyList<MemberStatisticGroupSnapshotResponse> groupSnapshots;
        if (scope == "Club")
        {
            groupSnapshots = [];
            var memberIds = await MembershipMemberIdsAsync(organizationId, cutoff, cancellationToken);
            var members = await LoadMembersAsync(organizationId, memberIds, cancellationToken);
            var overall = CalculateScope("Gesamtverein", null, members, template, cutoff, tiers);
            result = new MemberStatisticResultResponse("Club", [], overall);
        }
        else
        {
            var requestedIds = request.GroupIds?.Distinct().ToArray() ?? [];
            if (requestedIds.Length == 0)
                throw new ArgumentException("Bitte wählen Sie mindestens eine Gruppe aus.");
            var groups = await db.Groups.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && requestedIds.Contains(item.GroupId))
                .OrderBy(item => item.Name).ThenBy(item => item.GroupId)
                .ToListAsync(cancellationToken);
            if (groups.Count != requestedIds.Length)
                throw new KeyNotFoundException("Eine ausgewählte Gruppe wurde nicht gefunden.");
            groupSnapshots = groups.Select(group => new MemberStatisticGroupSnapshotResponse(
                group.GroupId, group.Name, group.IsActive, group.IsDeleted)).ToArray();

            var assignments = await LoadEffectiveAssignmentsAsync(organizationId, groups, cutoff, cancellationToken);
            var allMemberIds = assignments.Values.SelectMany(ids => ids).Distinct().ToArray();
            var members = await LoadMembersAsync(organizationId, allMemberIds, cancellationToken);
            var byId = members.ToDictionary(member => member.MemberId);
            var groupResults = new List<MemberStatisticScopeResultResponse>();
            foreach (var snapshot in groupSnapshots)
            {
                var ids = assignments.TryGetValue(snapshot.GroupId, out var selected) ? selected : [];
                var scopeMembers = ids.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
                groupResults.Add(CalculateScope(snapshot.Name, snapshot.GroupId, scopeMembers, template, cutoff, tiers));
            }
            var overallMembers = allMemberIds.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
            var overall = CalculateScope("Gesamt", null, overallMembers, template, cutoff, tiers);
            result = new MemberStatisticResultResponse("Groups", groupResults, overall);

            var legacySelections = groups.ToDictionary(item => item.GroupId, item => new HashSet<Guid>());
            foreach (var member in overallMembers)
            {
                var declared = ParseIds(member.GroupIds);
                foreach (var snapshot in groupSnapshots)
                {
                    if (declared.Contains(snapshot.GroupId) &&
                        !await db.GroupAssignments.AsNoTracking().AnyAsync(item =>
                            item.OrganizationId == organizationId && item.MemberId == member.MemberId &&
                            item.GroupId == snapshot.GroupId, cancellationToken))
                        legacySelections[snapshot.GroupId].Add(member.MemberId);
                }
            }
            var legacyCount = legacySelections.Values.SelectMany(item => item).Distinct().Count();
            if (legacyCount > 0)
                notes.Add($"Bei {legacyCount} Mitglied(ern) sind Gruppenzugehörigkeiten nur in den Stammdaten ohne erhaltenen Zeitraum vermerkt; diese wurden in der historischen Gruppenauswahl nicht berücksichtigt.");
            if (groups.Any(item => item.IsDeleted))
                notes.Add("Mindestens eine gewählte Gruppe befindet sich im Papierkorb; gezählt werden die dort gespeicherten Zuordnungen.");
        }

        var now = DateTimeOffset.UtcNow;
        var evaluation = new MemberStatisticEvaluation
        {
            MemberStatisticEvaluationId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberStatisticTemplateId = template.MemberStatisticTemplateId,
            TemplateName = template.Name,
            TemplateDefinition = JsonSerializer.Serialize(definition),
            CutoffDate = cutoff,
            CreatedAt = now,
            CreatedBy = actorId,
            Scope = scope,
            Groups = JsonSerializer.Serialize(groupSnapshots),
            Result = JsonSerializer.Serialize(result),
            DataNotes = JsonSerializer.Serialize(notes)
        };
        db.MemberStatisticEvaluations.Add(evaluation);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "MemberStatisticEvaluationCreated",
            EntityType = "MemberStatisticEvaluation",
            EntityId = evaluation.MemberStatisticEvaluationId,
            OccurredAt = now,
            ChangeSummary = $"Statistikauswertung „{template.Name}“ zum {cutoff:yyyy-MM-dd} erstellt: " +
                $"{result.Overall.PersonTotal} Personen (davon {result.Overall.UnknownAge.Total} Alter unbekannt), " +
                $"{result.Overall.CompanyCount} Firmen."
        });
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(evaluation);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteEvaluationAsync(
        Guid organizationId, Guid actorId, Guid evaluationId, CancellationToken cancellationToken)
    {
        var evaluation = await db.MemberStatisticEvaluations.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberStatisticEvaluationId == evaluationId, cancellationToken);
        if (evaluation is null) return false;
        db.MemberStatisticEvaluations.Remove(evaluation);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "MemberStatisticEvaluationDeleted",
            EntityType = "MemberStatisticEvaluation",
            EntityId = evaluationId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = $"Gespeicherte Statistikauswertung „{evaluation.TemplateName}“ zum {evaluation.CutoffDate:yyyy-MM-dd} gelöscht."
        });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<MemberStatisticCsvFile?> ExportCsvAsync(
        Guid organizationId, Guid evaluationId, CancellationToken cancellationToken)
    {
        var evaluation = await db.MemberStatisticEvaluations.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberStatisticEvaluationId == evaluationId, cancellationToken);
        if (evaluation is null) return null;
        var response = ToResponse(evaluation);
        var definition = response.TemplateDefinition;
        var tierDefinition = string.Join(", ", definition.AgeTiers.Select(item => item.Label));
        var scopes = response.Result.Scope == "Groups"
            ? response.Result.GroupResults.Append(response.Result.Overall).ToArray()
            : [response.Result.Overall];
        var headers = new[]
        {
            "Stichtag", "Erstellungszeitpunkt", "Vorlage", "Altersberechnung", "Altersstufen",
            "Geschlechteraufschlüsselung", "Umfang", "Altersstufe", "Gesamt", "Männlich", "Weiblich",
            "Divers", "Ohne Angabe"
        };
        var lines = new List<string> { string.Join(";", headers.Select(CsvExport.Escape)) };
        var created = response.CreatedAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        foreach (var scope in scopes)
        {
            var baseValues = new[]
            {
                response.CutoffDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                created,
                definition.Name,
                definition.CalculationMethod,
                tierDefinition,
                definition.IncludeGenderBreakdown ? "Ja" : "Nein",
                scope.Name
            };
            foreach (var tier in scope.AgeTiers)
                AddCsvRow(lines, baseValues, tier.Label, tier.Total, tier.Male, tier.Female, tier.Diverse, tier.Unspecified,
                    definition.IncludeGenderBreakdown);
            AddCsvRow(lines, baseValues, "Alter unbekannt", scope.UnknownAge.Total, scope.UnknownAge.Male,
                scope.UnknownAge.Female, scope.UnknownAge.Diverse, scope.UnknownAge.Unspecified,
                definition.IncludeGenderBreakdown);
            AddCsvRow(lines, baseValues, "Firmen", scope.CompanyCount, 0, 0, 0, 0, definition.IncludeGenderBreakdown);
            var totalMale = scope.AgeTiers.Sum(item => item.Male) + scope.UnknownAge.Male;
            var totalFemale = scope.AgeTiers.Sum(item => item.Female) + scope.UnknownAge.Female;
            var totalDiverse = scope.AgeTiers.Sum(item => item.Diverse) + scope.UnknownAge.Diverse;
            var totalUnspecified = scope.AgeTiers.Sum(item => item.Unspecified) + scope.UnknownAge.Unspecified;
            AddCsvRow(lines, baseValues, "Personen gesamt", scope.PersonTotal, totalMale, totalFemale, totalDiverse,
                totalUnspecified, definition.IncludeGenderBreakdown);
        }
        var body = new UTF8Encoding(false).GetBytes(string.Join("\r\n", lines) + "\r\n");
        var content = Encoding.UTF8.GetPreamble().Concat(body).ToArray();
        return new MemberStatisticCsvFile(content, $"mitgliederstatistik-{response.CutoffDate:yyyy-MM-dd}.csv");
    }

    /// <summary>Fügt eine Ergebniszeile mit allen Kennzahlen an die CSV-Ausgabe an.</summary>
    private static void AddCsvRow(
        List<string> lines, IReadOnlyList<string> baseValues, string label, int total, int male, int female,
        int diverse, int unspecified, bool includeGender)
    {
        var values = new List<string>(baseValues) { label, total.ToString(CultureInfo.InvariantCulture) };
        if (includeGender)
        {
            values.Add(male.ToString(CultureInfo.InvariantCulture));
            values.Add(female.ToString(CultureInfo.InvariantCulture));
            values.Add(diverse.ToString(CultureInfo.InvariantCulture));
            values.Add(unspecified.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            values.AddRange(["", "", "", ""]);
        }
        lines.Add(string.Join(";", values.Select(CsvExport.Escape)));
    }

    /// <summary>Lädt alle Mitglieder der Organisation einschließlich im Papierkorb vorhandener Datensätze.</summary>
    private async Task<List<Member>> LoadMembersAsync(
        Guid organizationId, IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        if (memberIds.Count == 0) return [];
        var ids = memberIds.ToArray();
        return await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && ids.Contains(item.MemberId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Ermittelt Mitglieder mit am Stichtag gültigem Mitgliedschaftszeitraum einschließlich Eintritts- und Austrittstag.</summary>
    private async Task<Guid[]> MembershipMemberIdsAsync(
        Guid organizationId, DateOnly cutoff, CancellationToken cancellationToken) =>
        (await db.Memberships.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.StartDate <= cutoff &&
                           (item.EndDate == null || item.EndDate >= cutoff))
            .Select(item => item.MemberId).Distinct().ToListAsync(cancellationToken)).ToArray();

    /// <summary>Lädt die am Stichtag gültigen Mitgliedszuordnungen der gewählten Gruppen inklusive Papierkorbschnappschüssen.</summary>
    private async Task<Dictionary<Guid, HashSet<Guid>>> LoadEffectiveAssignmentsAsync(
        Guid organizationId, IReadOnlyList<Group> groups, DateOnly cutoff, CancellationToken cancellationToken)
    {
        var result = groups.ToDictionary(group => group.GroupId, _ => new HashSet<Guid>());
        var ids = groups.Select(item => item.GroupId).ToArray();
        var assignments = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId != null &&
                           ids.Contains(item.GroupId))
            .ToListAsync(cancellationToken);
        foreach (var assignment in assignments)
        {
            if (assignment.ValidFrom is not null && assignment.ValidFrom > cutoff) continue;
            if (assignment.ValidUntil is not null && assignment.ValidUntil < cutoff) continue;
            result[assignment.GroupId].Add(assignment.MemberId!.Value);
        }

        var deletedIds = groups.Where(item => item.IsDeleted).Select(item => item.GroupId).ToHashSet();
        if (deletedIds.Count > 0)
        {
            var recycleEntries = await db.RecycleBinEntries.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.EntityType == "Group" &&
                               !item.IsPermanentlyDeleted && deletedIds.Contains(item.EntityId))
                .ToListAsync(cancellationToken);
            foreach (var entry in recycleEntries)
            {
                try
                {
                    var snapshot = JsonSerializer.Deserialize<GroupSnapshot>(entry.EntityData);
                    if (snapshot?.Assignments is null || !result.ContainsKey(entry.EntityId)) continue;
                    foreach (var assignment in snapshot.Assignments.Where(item => item.MemberId != null))
                    {
                        if (assignment.ValidFrom is not null && assignment.ValidFrom > cutoff) continue;
                        if (assignment.ValidUntil is not null && assignment.ValidUntil < cutoff) continue;
                        result[entry.EntityId].Add(assignment.MemberId!.Value);
                    }
                }
                catch (JsonException)
                {
                }
            }
        }
        return result;
    }

    /// <summary>Berechnet die Altersstufen- und Geschlechterzahlen eines Gruppen- oder Gesamtergebnisses.</summary>
    private static MemberStatisticScopeResultResponse CalculateScope(
        string name, Guid? groupId, IReadOnlyList<Member> members, MemberStatisticTemplate template,
        DateOnly cutoff, IReadOnlyList<MemberStatisticAgeTierResponse> tiers)
    {
        var tierCounts = tiers.Select(_ => new MutableCount()).ToArray();
        var unknown = new MutableCount();
        var companies = 0;
        var personTotal = 0;
        foreach (var member in members)
        {
            if (member.MemberType == "Company")
            {
                companies++;
                continue;
            }
            personTotal++;
            var age = ComputeAge(member.BirthDate, cutoff, template.CalculationMethod);
            if (age is null)
            {
                unknown.Add(member.Gender, template.IncludeGenderBreakdown);
                continue;
            }
            var index = -1;
            for (var i = 0; i < tiers.Count; i++)
            {
                if (age.Value >= tiers[i].AgeFrom && (tiers[i].AgeTo is null || age.Value <= tiers[i].AgeTo))
                {
                    index = i;
                    break;
                }
            }
            if (index >= 0) tierCounts[index].Add(member.Gender, template.IncludeGenderBreakdown);
            else unknown.Add(member.Gender, template.IncludeGenderBreakdown);
        }
        return new MemberStatisticScopeResultResponse(
            groupId, name,
            tiers.Select((tier, index) => new MemberStatisticAgeRowResponse(
                tier.AgeFrom, tier.AgeTo, tier.Label, tierCounts[index].Total, tierCounts[index].Male,
                tierCounts[index].Female, tierCounts[index].Diverse, tierCounts[index].Unspecified)).ToArray(),
            new MemberStatisticCountResponse(unknown.Total, unknown.Male, unknown.Female, unknown.Diverse, unknown.Unspecified),
            personTotal, companies);
    }

    /// <summary>Berechnet das Alter zum Stichtag nach vollendetem Lebensjahr oder Jahrdifferenz.</summary>
    public static int? ComputeAge(DateOnly? birthDate, DateOnly cutoff, string? calculationMethod)
    {
        if (birthDate is not { } birth || birth > cutoff) return null;
        if (calculationMethod == YearDifferenceMethod) return cutoff.Year - birth.Year;
        var birthday = birth.Month == 2 && birth.Day == 29 && !DateTime.IsLeapYear(cutoff.Year)
            ? new DateOnly(cutoff.Year, 3, 1)
            : new DateOnly(cutoff.Year, birth.Month, birth.Day);
        var age = cutoff.Year - birth.Year;
        return cutoff < birthday ? age - 1 : age;
    }

    /// <summary>Validiert Vorlageneingaben und prüft lückenlose Altersstufen ab 0 mit offenem Ende.</summary>
    private static ValidatedTemplate ValidateTemplate(MemberStatisticTemplateRequest request)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Bitte geben Sie einen Namen für die Statistikvorlage an.");
        if (name.Length > 200) throw new ArgumentException("Der Name der Statistikvorlage darf höchstens 200 Zeichen lang sein.");
        if (request.CalculationMethod is not (CompletedAgeMethod or YearDifferenceMethod))
            throw new ArgumentException("Bitte wählen Sie eine gültige Altersberechnung aus.");
        var tiers = request.AgeTiers?.Select(item => new MemberStatisticAgeTierResponse(
            item.AgeFrom, item.AgeTo, TierLabel(item.AgeFrom, item.AgeTo))).ToArray() ?? [];
        if (tiers.Length == 0) throw new ArgumentException("Bitte definieren Sie mindestens eine Altersstufe.");
        if (tiers.Length > 1000) throw new ArgumentException("Es können höchstens 1000 Altersstufen definiert werden.");
        var expectedFrom = 0;
        for (var index = 0; index < tiers.Length; index++)
        {
            var tier = tiers[index];
            if (tier.AgeFrom != expectedFrom)
                throw new ArgumentException("Die Altersstufen müssen lückenlos und überschneidungsfrei ab 0 beginnen.");
            if (tier.AgeTo is null)
            {
                if (index != tiers.Length - 1)
                    throw new ArgumentException("Nur die letzte Altersstufe darf nach oben offen sein.");
                break;
            }
            if (tier.AgeTo < tier.AgeFrom)
                throw new ArgumentException("Das obere Ende einer Altersstufe darf nicht vor dem unteren Ende liegen.");
            if (tier.AgeTo == int.MaxValue)
                throw new ArgumentException("Die Altersgrenze ist zu groß.");
            expectedFrom = tier.AgeTo.Value + 1;
            if (index == tiers.Length - 1)
                throw new ArgumentException("Die letzte Altersstufe muss nach oben offen sein.");
        }
        return new ValidatedTemplate(name, request.CalculationMethod, request.IncludeGenderBreakdown,
            tiers.Select(item => new AgeTierInput(item.AgeFrom, item.AgeTo)).ToArray());
    }

    /// <summary>Formatiert eine Altersstufe für Anzeige und CSV-Export.</summary>
    private static string TierLabel(int ageFrom, int? ageTo) =>
        ageTo is null ? (ageFrom == 0 ? "Alle Altersstufen" : $"{ageFrom} Jahre und älter")
            : ageFrom == ageTo ? $"{ageFrom} Jahre"
                : $"{ageFrom}–{ageTo.Value} Jahre";

    /// <summary>Liest das lokale heutige Datum der Organisation für die Zukunftsprüfung.</summary>
    private async Task<DateOnly> LocalTodayAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var zoneId = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleOrDefaultAsync(cancellationToken) ?? "UTC";
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
    }

    /// <summary>Wandelt eine gespeicherte Vorlage in die API-Antwort um.</summary>
    private static MemberStatisticTemplateResponse ToResponse(MemberStatisticTemplate template) =>
        new(template.MemberStatisticTemplateId, template.Name, template.CalculationMethod,
            template.IncludeGenderBreakdown,
            template.AgeTiers.OrderBy(item => item.AgeFrom)
                .Select(item => new MemberStatisticAgeTierResponse(
                    item.AgeFrom, item.AgeTo, TierLabel(item.AgeFrom, item.AgeTo))).ToArray(),
            template.CreatedAt, template.UpdatedAt);

    /// <summary>Stellt eine gespeicherte Auswertung aus ihren Snapshots wieder her.</summary>
    private static MemberStatisticEvaluationResponse ToResponse(MemberStatisticEvaluation evaluation)
    {
        var definition = JsonSerializer.Deserialize<MemberStatisticTemplateDefinitionResponse>(evaluation.TemplateDefinition)
            ?? new MemberStatisticTemplateDefinitionResponse(evaluation.TemplateName, CompletedAgeMethod, false, []);
        var groups = JsonSerializer.Deserialize<MemberStatisticGroupSnapshotResponse[]>(evaluation.Groups) ?? [];
        var result = JsonSerializer.Deserialize<MemberStatisticResultResponse>(evaluation.Result)
            ?? new MemberStatisticResultResponse(evaluation.Scope, [],
                new MemberStatisticScopeResultResponse(null, "Gesamt", [], new MemberStatisticCountResponse(0, 0, 0, 0, 0), 0, 0));
        var notes = JsonSerializer.Deserialize<string[]>(evaluation.DataNotes) ?? [];
        return new MemberStatisticEvaluationResponse(
            evaluation.MemberStatisticEvaluationId, evaluation.MemberStatisticTemplateId, evaluation.CutoffDate,
            evaluation.CreatedAt, evaluation.Scope, definition, groups, result, notes);
    }

    /// <summary>Liest eine gespeicherte Guid-Liste aus dem Mitgliedsstammdatenfeld.</summary>
    private static Guid[] ParseIds(string json)
    {
        try { return JsonSerializer.Deserialize<Guid[]>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Zählt eine Person in Alters- und Geschlechterzählern.</summary>
    private sealed class MutableCount
    {
        public int Total { get; private set; }
        public int Male { get; private set; }
        public int Female { get; private set; }
        public int Diverse { get; private set; }
        public int Unspecified { get; private set; }

        /// <summary>Erhöht die Gesamtzahl und bei aktivierter Aufschlüsselung die passende Geschlechterzahl.</summary>
        public void Add(string? gender, bool includeGender)
        {
            Total++;
            if (!includeGender) return;
            switch (gender?.Trim().ToLowerInvariant())
            {
                case "m": Male++; break;
                case "w": Female++; break;
                case "d": Diverse++; break;
                default: Unspecified++; break;
            }
        }
    }

    /// <summary>Enthält eine validierte Altersstufe vor dem Speichern.</summary>
    private sealed record AgeTierInput(int AgeFrom, int? AgeTo);

    /// <summary>Enthält alle validierten Vorlagenangaben.</summary>
    private sealed record ValidatedTemplate(
        string Name, string CalculationMethod, bool IncludeGenderBreakdown, IReadOnlyList<AgeTierInput> AgeTiers);

    /// <summary>Liest die im Papierkorb gespeicherten Gruppen- und Zuordnungsdaten einer gelöschten Gruppe.</summary>
    private sealed record GroupSnapshot(RecycleGroup? Group, GroupAssignment[]? Assignments);

    /// <summary>Enthält die zu einem Papierkorbschnappschuss gehörenden Gruppeneigenschaften.</summary>
    private sealed record RecycleGroup(string? Name);
}
