using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Übernimmt explizit bestätigte Mitglieder und Beitragszuordnungen aus einer geprüften DFBNet-Datei.</summary>
public sealed class DfbNetImportService(
    WeVereinDbContext db, IDfbNetPreviewService preview, IDataProtectionProvider protection) : IDfbNetImportService
{
    private readonly IDataProtector protector = protection.CreateProtector("DfbNetImportRevision.v1");
    private static readonly string[] DateFormats = ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"];

    /// <summary>Bindet die Vorschau an die Quelldatei und den geprüften Vereinsdatenstand.</summary>
    public async Task<DfbNetPreviewResponse> PreviewAsync(Guid organizationId, Guid actorId, byte[] file, CancellationToken cancellationToken)
    {
        var revision = await FingerprintAsync(organizationId, actorId, file, cancellationToken);
        await using var stream = new MemoryStream(file, writable: false);
        var result = await preview.PreviewAsync(organizationId, stream, cancellationToken);
        if (revision != await FingerprintAsync(organizationId, actorId, file, cancellationToken))
            throw new DfbNetImportConflictException("Vereinsdaten haben sich während der Vorschau geändert. Bitte erstellen Sie eine neue Vorschau.");
        return result with { Revision = protector.Protect(revision) };
    }

    /// <summary>Prüft Vorschau und Auswahl erneut und speichert die gültigen Zeilen transaktional.</summary>
    public async Task<DfbNetImportResponse> ImportAsync(Guid organizationId, Guid actorId, byte[] file, DfbNetImportRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Revision) || request.Members is null)
            throw new ArgumentException("Die Vorschau und die bestätigten Entscheidungen sind erforderlich.");
        string revision;
        try { revision = protector.Unprotect(request.Revision); }
        catch (CryptographicException) { throw new ArgumentException("Die Vorschauversion ist ungültig. Bitte erstellen Sie eine neue Vorschau."); }

        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        if (revision != await FingerprintAsync(organizationId, actorId, file, cancellationToken))
            throw new DfbNetImportConflictException("Datei oder Vereinsdaten haben sich seit der Vorschau geändert. Bitte erstellen Sie eine neue Vorschau.");
        await using var stream = new MemoryStream(file, writable: false);
        var source = await preview.PreviewAsync(organizationId, stream, cancellationToken);
        if (request.Draft is not null)
        {
            var draft = await db.DfbNetImportDrafts.AsNoTracking().SingleOrDefaultAsync(
                item => item.OrganizationId == organizationId && item.DfbNetImportDraftId == request.Draft.Id, cancellationToken)
                ?? throw new DfbNetImportConflictException("Der Entwurf ist nicht mehr verfügbar. Bitte erstellen Sie eine neue Vorschau.");
            DfbNetDraftService.EnsureVersion(draft, request.Draft.Version);
            var draftFields = JsonSerializer.Deserialize<Dictionary<string, string>>(draft.SourceData)
                ?? throw new InvalidOperationException("Die gespeicherten Entwurfsdaten sind ungültig.");
            var fields = new Dictionary<string, string>(draftFields, StringComparer.OrdinalIgnoreCase);
            if (source.Members.Count != 1 || source.Columns.Count != fields.Count ||
                source.Columns.Where((column, index) => !fields.TryGetValue(column, out var value) ||
                    value != source.Members[0].SourceValues[index]).Any())
                throw new DfbNetImportConflictException("Die Vorschau entspricht nicht der gespeicherten Entwurfsversion.");
        }
        if (request.Members.Any(item => item is null || string.IsNullOrWhiteSpace(item.MemberChoice)) ||
            request.Members.GroupBy(item => item.Row).Any(group => group.Count() != 1) ||
            request.Members.Any(item => source.Members.All(row => row.Row != item.Row)))
            throw new ArgumentException("Die Mitgliederentscheidungen enthalten ungültige oder doppelte Zeilen.");
        if (request.Members.Where(item => Guid.TryParse(item.MemberChoice, out _))
            .GroupBy(item => Guid.Parse(item.MemberChoice)).Any(group => group.Count() > 1))
            throw new ArgumentException("Mehrere CSV-Zeilen dürfen nicht demselben Mitglied zugeordnet werden.");
        var oldField = request.Members.Any(item => item.MemberChoice != "skip")
            ? await DfbNetOldNumberField.GetAsync(db, organizationId, true, cancellationToken) : null;
        using var bulkScope = new AutoDetectChangesScope(db);
        var existingGroups = await db.ContributionGroups.Where(item => item.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var createdGroups = new Dictionary<(string Department, string Name), ContributionGroup>();
        var departments = await db.Groups.Where(item => item.OrganizationId == organizationId && !item.IsDeleted && !item.IsMainGroup).ToListAsync(cancellationToken);
        var createdDepartments = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
        await db.GroupAssignments.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        await db.ContributionGroupAssignments.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        await db.ContributionPayerAssignments.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        await db.MemberBankAccounts.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        await db.DirectDebitMandates.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        await db.ExternalPayers.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        var honors = await db.Honors.Where(item => item.OrganizationId == organizationId).ToListAsync(cancellationToken);
        await db.MemberHonors.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        var createdHonors = new Dictionary<string, Honor>(StringComparer.OrdinalIgnoreCase);
        var today = await TodayAsync(organizationId, cancellationToken);
        var results = new List<DfbNetImportMemberResult>();
        var pendingPayers = new List<(DfbNetMemberDecision Decision, Member Member, bool PayerIsSelf, bool PayerHolderIsSelf, Dictionary<string, string> Values, List<string> Imported, List<string> Issues)>();

        foreach (var decision in request.Members)
        {
            var row = source.Members.Single(item => item.Row == decision.Row);
            var imported = new List<string>();
            var issues = new List<string>();
            var values = source.Columns.Select((column, index) => (column, row.SourceValues[index]))
                .ToDictionary(item => item.column, item => item.Item2, StringComparer.OrdinalIgnoreCase);
            var sourceData = JsonSerializer.Serialize(values);
            if (decision.MemberChoice == "skip") continue;
            if (decision.Contributions is null || decision.Contributions.Any(item => item is null || string.IsNullOrWhiteSpace(item.GroupChoice)) ||
                decision.Contributions.GroupBy(item => (item.DepartmentIndex, item.ContributionIndex)).Any(group => group.Count() > 1) ||
                decision.Contributions.Any(item => item.DepartmentIndex < 0 || item.DepartmentIndex >= row.Departments.Count ||
                    item.ContributionIndex < 0 || item.ContributionIndex >= row.Departments[item.DepartmentIndex].Contributions.Count))
                throw new ArgumentException("Die Beitragsentscheidungen enthalten ungültige oder doppelte Einträge.");
            if (decision.Departments is not null &&
                (decision.Departments.Any(item => item is null || string.IsNullOrWhiteSpace(item.GroupChoice) ||
                    item.DepartmentIndex < 0 || item.DepartmentIndex >= row.Departments.Count) ||
                 decision.Departments.GroupBy(item => item.DepartmentIndex).Any(group => group.Count() > 1)))
                throw new ArgumentException("Die Abteilungsentscheidungen enthalten ungültige oder doppelte Einträge.");
            Member? member;
            if (decision.MemberChoice == "new")
            {
                if (row.FieldIssues.Any(item => new[] { "Vorname", "Nachname", "Geburtsdatum", "Straße", "Ort", "PLZ" }.Contains(item.Column, StringComparer.OrdinalIgnoreCase)) ||
                    row.FirstName?.Length > 100 || row.LastName?.Length > 100)
                {
                    var draft = request.Draft is not null
                        ? await db.DfbNetImportDrafts.SingleAsync(item => item.OrganizationId == organizationId && item.DfbNetImportDraftId == request.Draft.Id, cancellationToken)
                        : null;
                    if (draft is null)
                    {
                        draft = new DfbNetImportDraft { DfbNetImportDraftId = Guid.NewGuid(), OrganizationId = organizationId,
                            ExternalNumber = row.ExternalNumber ?? "", SourceData = sourceData, Issues = "[]" };
                        db.DfbNetImportDrafts.Add(draft);
                    }
                    issues.Add("Pflichtangaben fehlen oder sind ungültig; die Zeile wurde als Entwurf gespeichert.");
                    draft.SourceData = sourceData;
                    draft.Issues = JsonSerializer.Serialize(issues);
                    results.Add(new(row.Row, null, imported, issues));
                    continue;
                }
                member = new Member { MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person", Status = "Active" };
                await MemberNumberAllocator.AssignAsync(db, member, cancellationToken);
                db.Members.Add(member);
                imported.Add("Mitglied angelegt");
            }
            else
            {
                if (!Guid.TryParse(decision.MemberChoice, out var memberId) ||
                    (row.OldNumberMatches?.All(item => item.Id != memberId) != false && row.Matches.All(item => item.Id != memberId)))
                    throw new ArgumentException("Die gewählte Mitgliederzuordnung entspricht nicht der Vorschau.");
                if (row.OldNumberMatches?.Any(item => item.Id == memberId && item.InRecycleBin) == true)
                {
                    if (!decision.RestoreMember)
                        throw new ArgumentException("Die Wiederherstellung des Mitglieds muss ausdrücklich bestätigt werden.");
                    var autoDetect = db.ChangeTracker.AutoDetectChangesEnabled;
                    db.ChangeTracker.AutoDetectChangesEnabled = true;
                    try
                    {
                        var restored = await new RecycleBinService(db).RestoreAsync(
                            organizationId, actorId, "Member", memberId, cancellationToken);
                        if (restored is null)
                            throw new DfbNetImportConflictException("Das Mitglied ist nicht mehr im Papierkorb verfügbar.");
                    }
                    catch (InvalidOperationException exception)
                    {
                        throw new DfbNetImportConflictException($"Das Mitglied konnte nicht wiederhergestellt werden: {exception.Message}");
                    }
                    finally
                    {
                        db.ChangeTracker.AutoDetectChangesEnabled = autoDetect;
                    }
                    imported.Add("Mitglied aus dem Papierkorb wiederhergestellt");
                }
                member = await db.Members.SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted, cancellationToken)
                    ?? throw new DfbNetImportConflictException("Das gewählte Mitglied ist nicht mehr verfügbar.");
                imported.Add("Mitglied aktualisiert");
            }

            ApplyMember(row, values, member, issues);
            ApplyImportedHonors(organizationId, member, values, issues, honors, createdHonors);
            if (oldField is not null && !DfbNetOldNumberField.Write(member, oldField.CustomFieldId, row.ExternalNumber))
                issues.Add("Alte Mitgliedsnummer: Der vorhandene Freifeldwert weicht ab und wurde nicht überschrieben. Bitte prüfen.");
            db.DfbNetImportSources.Add(new DfbNetImportSource
            {
                DfbNetImportSourceId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = member.MemberId,
                ExternalNumber = row.ExternalNumber ?? "", SourceData = sourceData, ImportedAt = DateTimeOffset.UtcNow
            });
            var oldDraft = request.Draft is null ? null : await db.DfbNetImportDrafts.SingleOrDefaultAsync(
                item => item.OrganizationId == organizationId && item.DfbNetImportDraftId == request.Draft.Id, cancellationToken);
            if (oldDraft is not null) db.DfbNetImportDrafts.Remove(oldDraft);

            var memberDepartmentGroups = new Dictionary<int, Group>();
            foreach (var choice in decision.Departments ?? [])
            {
                if (choice.GroupChoice == "skip") continue;
                var department = row.Departments[choice.DepartmentIndex];
                if (string.Equals(department.Name.Trim(), MainGroupService.MainGroupName,
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!TryDate(department.Start, today, out var start) || !TryDate(department.End, null, out var end) ||
                    start is null || (end is not null && end < start))
                {
                    issues.Add($"Abteilung {department.Name}: Zeitraum ist ungültig.");
                    continue;
                }
                Group? group;
                if (choice.GroupChoice == "new")
                {
                    var name = department.Name.Trim();
                    if (!createdDepartments.TryGetValue(name, out group))
                    {
                        if (name.Length > 200 || departments.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                        {
                            issues.Add($"Abteilung {department.Name}: Der Gruppenname existiert bereits; bitte die Zuordnung erneut prüfen.");
                            continue;
                        }
                        group = new Group { GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = name };
                        db.Groups.Add(group);
                        departments.Add(group);
                        createdDepartments.Add(name, group);
                    }
                }
                else
                {
                    if (!Guid.TryParse(choice.GroupChoice, out var groupId) || department.Matches.All(item => item.Id != groupId))
                        throw new ArgumentException("Die gewählte Abteilung entspricht nicht der Vorschau.");
                    group = departments.SingleOrDefault(item => item.GroupId == groupId)
                        ?? throw new DfbNetImportConflictException("Die gewählte Abteilung ist nicht mehr verfügbar.");
                    if (!group.IsActive) { issues.Add($"Abteilung {department.Name}: Die Gruppe ist inaktiv."); continue; }
                }
                if (end < today || (start > today && !choice.IncludeFuture))
                {
                    imported.Add($"Abteilung {department.Name} wegen ihres Zeitraums nicht zugeordnet");
                    continue;
                }
                var existing = db.GroupAssignments.Local.FirstOrDefault(item => item.OrganizationId == organizationId &&
                    item.GroupId == group.GroupId && item.MemberId == member.MemberId);
                if (existing is not null)
                {
                    if (existing.ValidFrom is null || (existing.ValidFrom == start && existing.ValidUntil == end))
                    {
                        memberDepartmentGroups[choice.DepartmentIndex] = group;
                        imported.Add($"Abteilung {department.Name} bereits zugeordnet");
                    }
                    else
                        issues.Add($"Abteilung {department.Name}: Ein anderer Zeitraum ist bereits zugeordnet und muss geprüft werden.");
                    continue;
                }
                db.GroupAssignments.Add(new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                    GroupId = group.GroupId, MemberId = member.MemberId, ValidFrom = start, ValidUntil = end });
                memberDepartmentGroups[choice.DepartmentIndex] = group;
                imported.Add($"Abteilung {department.Name} zugeordnet");
            }

            await MainGroupService.SynchronizeAsync(
                db, organizationId, member.MemberId, member.EntryDate, member.ExitDate, cancellationToken,
                initializeContribution: false);
            if (member.EntryDate is not null)
            {
                imported.Add("Hauptverein zugeordnet");
            }

            var importedMainGroup = db.Groups.Local.FirstOrDefault(item =>
                                        item.OrganizationId == organizationId && item.IsMainGroup && !item.IsDeleted)
                                    ?? await db.Groups.FirstOrDefaultAsync(item =>
                                        item.OrganizationId == organizationId && item.IsMainGroup && !item.IsDeleted,
                                        cancellationToken);
            var memberContributionGroupIds = new HashSet<Guid>();
            foreach (var choice in decision.Contributions)
            {
                if (choice.GroupChoice == "skip") continue;
                var department = row.Departments[choice.DepartmentIndex];
                var contribution = department.Contributions[choice.ContributionIndex];
                if (contribution.IntervalIssue is not null)
                    issues.Add($"Beitrag {contribution.Name}: {contribution.IntervalIssue}");
                if (!TryDate(department.Start, today, out var departmentStart) || !TryDate(department.End, null, out var departmentEnd) ||
                    !TryDate(contribution.Start, departmentStart, out var start) || !TryDate(contribution.End, null, out var end) ||
                    start is null || departmentStart is null || (departmentEnd is not null && departmentEnd < departmentStart) || (end is not null && end < start))
                {
                    issues.Add($"Beitrag {contribution.Name}: Zeitraum ist ungültig.");
                    continue;
                }
                if (departmentStart > start) start = departmentStart;
                if (departmentEnd is not null && (end is null || departmentEnd < end)) end = departmentEnd;
                if (end is not null && end < start)
                {
                    issues.Add($"Beitrag {contribution.Name}: Abteilungs- und Beitragszeitraum überschneiden sich nicht.");
                    continue;
                }
                ContributionGroup? group;
                if (choice.GroupChoice is "new" or "new-shared")
                {
                    var key = (choice.GroupChoice == "new-shared" ? "" : department.Name.Trim().ToUpperInvariant(), contribution.Name.Trim().ToUpperInvariant());
                    if (!createdGroups.TryGetValue(key, out group))
                    {
                        var groupName = contribution.Name.Trim();
                        if (choice.GroupChoice == "new" && existingGroups.Any(item => string.Equals(item.Name, groupName, StringComparison.OrdinalIgnoreCase)))
                            groupName = $"{groupName} ({department.Name.Trim()})";
                        if (groupName.Length > 200 || existingGroups.Any(item => string.Equals(item.Name, groupName, StringComparison.OrdinalIgnoreCase)))
                        {
                            issues.Add($"Beitrag {contribution.Name}: Der Gruppenname existiert bereits; bitte die Zuordnung erneut prüfen.");
                            continue;
                        }
                        decimal? sourceAmount = null;
                        if (contribution.Amount is not null)
                        {
                            if (!decimal.TryParse(contribution.Amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.GetCultureInfo("de-DE"), out var parsed) || parsed < 0)
                            {
                                issues.Add($"Beitrag {contribution.Name}: Der Originalbetrag ist ungültig.");
                                continue;
                            }
                            sourceAmount = parsed;
                        }
                        group = new ContributionGroup { ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId,
                            Name = groupName, AnnualAmount = null, Currency = "EUR", EntryRule = "FullYear", IsActive = false,
                            Scope = "Group", CreatedFromDfbNet = true,
                            SourceAmount = sourceAmount, SourceInterval = contribution.Interval };
                        db.ContributionGroups.Add(group);
                        existingGroups.Add(group);
                        createdGroups.Add(key, group);
                    }
                    else if (!string.Equals(group.SourceInterval, contribution.Interval, StringComparison.OrdinalIgnoreCase) ||
                        (contribution.Amount is not null && (!decimal.TryParse(contribution.Amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                            CultureInfo.GetCultureInfo("de-DE"), out var repeatedAmount) || group.SourceAmount != repeatedAmount)))
                    {
                        issues.Add($"Beitrag {contribution.Name}: Originalbetrag oder Intervall widersprechen der bereits angelegten Gruppe.");
                        continue;
                    }
                }
                else
                {
                    if (!Guid.TryParse(choice.GroupChoice, out var groupId) || contribution.Matches.All(item => item.Id != groupId))
                        throw new ArgumentException("Die gewählte Beitragsgruppe entspricht nicht der Vorschau.");
                    group = existingGroups.SingleOrDefault(item => item.ContributionGroupId == groupId)
                        ?? throw new DfbNetImportConflictException("Die gewählte Beitragsgruppe ist nicht mehr verfügbar.");
                }
                if (end < today || (start > today && !choice.IncludeFuture))
                {
                    imported.Add($"Beitrag {contribution.Name} wegen seines Zeitraums nicht zugeordnet");
                    continue;
                }
                memberDepartmentGroups.TryGetValue(choice.DepartmentIndex, out var departmentGroup);
                if (departmentGroup is null && importedMainGroup is not null &&
                    string.Equals(department.Name.Trim(), importedMainGroup.Name.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    departmentGroup = importedMainGroup;
                if (departmentGroup is not null && group.GroupId is null)
                    group.GroupId = departmentGroup.GroupId;
                var overlaps = db.ContributionGroupAssignments.Local.Where(item =>
                    item.OrganizationId == organizationId && item.MemberId == member.MemberId &&
                    item.ContributionGroupId == group.ContributionGroupId &&
                    (item.ValidUntil == null || item.ValidUntil >= start) &&
                    (end == null || item.ValidFrom <= end)).ToArray();
                if (overlaps.Length > 0)
                {
                    if (overlaps.All(item => item.ValidUntil == end &&
                        (item.ValidFrom == start ||
                         (string.IsNullOrWhiteSpace(contribution.Start) && string.IsNullOrWhiteSpace(department.Start) && item.ValidFrom <= start))))
                    {
                        if (departmentGroup is not null)
                        {
                            foreach (var overlap in overlaps.Where(item => item.GroupId is null))
                                overlap.GroupId = departmentGroup.GroupId;
                        }
                        memberContributionGroupIds.Add(group.ContributionGroupId);
                        imported.Add($"Beitrag {contribution.Name} bereits zugeordnet");
                    }
                    else
                        issues.Add($"Beitrag {contribution.Name}: Ein überlappender Zeitraum ist bereits zugeordnet und muss geprüft werden.");
                    continue;
                }
                if ((!group.IsActive || group.AnnualAmount is null) &&
                    !(group.CreatedFromDfbNet && !group.IsActive && group.AnnualAmount is null))
                {
                    issues.Add($"Beitrag {contribution.Name}: Die bestehende Beitragsgruppe ist inaktiv.");
                    continue;
                }
                db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
                {
                    ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = member.MemberId,
                    ContributionGroupId = group.ContributionGroupId, GroupId = departmentGroup?.GroupId,
                    ValidFrom = start.Value, ValidUntil = end,
                    AnnualAmountAtAssignment = group.AnnualAmount, EntryRuleAtAssignment = group.EntryRule, CurrencyAtAssignment = group.Currency
                });
                memberContributionGroupIds.Add(group.ContributionGroupId);
                imported.Add($"Beitrag {contribution.Name} zugeordnet");
            }
            if (memberContributionGroupIds.Count > 0)
            {
                var mainGroup = db.Groups.Local.FirstOrDefault(item =>
                                    item.OrganizationId == organizationId && item.IsMainGroup && !item.IsDeleted)
                                ?? await db.Groups.FirstOrDefaultAsync(item =>
                                    item.OrganizationId == organizationId && item.IsMainGroup && !item.IsDeleted,
                                    cancellationToken);
                if (mainGroup?.ContributionGroupId is { } mainContributionGroupId &&
                    memberContributionGroupIds.Contains(mainContributionGroupId))
                {
                    var hasMainContribution = db.ContributionGroupAssignments.Local.Any(item =>
                                                  item.OrganizationId == organizationId &&
                                                  item.MemberId == member.MemberId &&
                                                  item.GroupId == mainGroup.GroupId) ||
                                              await db.ContributionGroupAssignments.AnyAsync(item =>
                                                  item.OrganizationId == organizationId &&
                                                  item.MemberId == member.MemberId &&
                                                  item.GroupId == mainGroup.GroupId,
                                                  cancellationToken);
                    var mainContributionGroup = db.ContributionGroups.Local.FirstOrDefault(item =>
                                                   item.OrganizationId == organizationId &&
                                                   item.ContributionGroupId == mainContributionGroupId)
                                               ?? await db.ContributionGroups.AsNoTracking().FirstOrDefaultAsync(item =>
                                                   item.OrganizationId == organizationId &&
                                                   item.ContributionGroupId == mainContributionGroupId,
                                                   cancellationToken);
                    if (!hasMainContribution && mainContributionGroup is not null)
                    {
                        var mainAssignment = db.GroupAssignments.Local.FirstOrDefault(item =>
                                                  item.OrganizationId == organizationId &&
                                                  item.GroupId == mainGroup.GroupId &&
                                                  item.MemberId == member.MemberId)
                                              ?? await db.GroupAssignments.AsNoTracking().FirstOrDefaultAsync(item =>
                                                  item.OrganizationId == organizationId &&
                                                  item.GroupId == mainGroup.GroupId &&
                                                  item.MemberId == member.MemberId,
                                                  cancellationToken);
                        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
                        {
                            ContributionGroupAssignmentId = Guid.NewGuid(),
                            OrganizationId = organizationId,
                            MemberId = member.MemberId,
                            GroupId = mainGroup.GroupId,
                            ContributionGroupId = mainContributionGroup.ContributionGroupId,
                            ValidFrom = mainAssignment?.ValidFrom ?? member.EntryDate ?? today,
                            ValidUntil = mainAssignment?.ValidUntil ?? member.ExitDate,
                            AnnualAmountAtAssignment = mainContributionGroup.AnnualAmount,
                            EntryRuleAtAssignment = mainContributionGroup.EntryRule,
                            CurrencyAtAssignment = mainContributionGroup.Currency
                        });
                        imported.Add("Beitragsgruppe Hauptverein aus Import ermittelt");
                    }
                }
            }
            if (decision.Departments is null && row.Departments.Count > 0) issues.Add("Abteilungszuordnungen wurden nicht bestätigt.");
            if (row.Payer is not null && decision.Payer is null && !row.PayerIsSelf) issues.Add("Die Zahlerzuordnung wurde nicht bestätigt.");
            results.Add(new(row.Row, member.MemberId, imported, issues));
            pendingPayers.Add((decision, member, row.PayerIsSelf, row.PayerHolderIsSelf, values, imported, issues));
        }
        foreach (var pending in pendingPayers)
        {
            var choice = pending.PayerIsSelf ? new DfbNetPayerDecision("self") : pending.Decision.Payer;
            if (choice is null || choice.Choice == "keep") continue;
            if (string.IsNullOrWhiteSpace(choice.Choice))
                throw new ArgumentException("Die bestätigte Zahlerauswahl ist erforderlich.");
            Guid? payerMemberId = null;
            Guid? externalPayerId = null;
            if (choice.Choice == "self") { }
            else if (choice.Choice.StartsWith("member:", StringComparison.Ordinal) &&
                Guid.TryParse(choice.Choice["member:".Length..], out var selectedMember) &&
                source.PayerMembers?.Any(item => item.Id == selectedMember) == true)
                payerMemberId = selectedMember;
            else if (choice.Choice.StartsWith("row:", StringComparison.Ordinal) &&
                int.TryParse(choice.Choice["row:".Length..], out var payerRow))
                payerMemberId = pendingPayers.SingleOrDefault(item => item.Decision.Row == payerRow).Member?.MemberId
                    ?? throw new ArgumentException("Die gewählte Zahlerzeile wurde nicht als Mitglied übernommen.");
            else if (choice.Choice.StartsWith("external:", StringComparison.Ordinal) &&
                Guid.TryParse(choice.Choice["external:".Length..], out var selectedExternal) &&
                source.ExternalPayers?.Any(item => item.Id == selectedExternal) == true)
                externalPayerId = selectedExternal;
            else if (choice.Choice == "new-external")
            {
                var name = choice.ExternalName?.Trim();
                if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
                    throw new ArgumentException("Für einen neuen externen Zahler ist ein Name mit höchstens 200 Zeichen erforderlich.");
                var existingExternal = db.ExternalPayers.Local.FirstOrDefault(item => item.OrganizationId == organizationId &&
                    string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
                if (existingExternal is not null)
                {
                    if (db.Entry(existingExternal).State != EntityState.Added)
                        throw new DfbNetImportConflictException("Ein externer Zahler mit diesem Namen existiert bereits; bitte wählen Sie ihn aus.");
                    externalPayerId = existingExternal.ExternalPayerId;
                }
                else
                {
                    var external = new ExternalPayer { ExternalPayerId = Guid.NewGuid(), OrganizationId = organizationId, Name = name };
                    db.ExternalPayers.Add(external);
                    externalPayerId = external.ExternalPayerId;
                }
            }
            else throw new ArgumentException("Die bestätigte Zahlerauswahl ist ungültig.");
            if (payerMemberId == pending.Member.MemberId)
                throw new ArgumentException("Für Selbstzahlung wählen Sie bitte ausdrücklich Selbstzahlung aus.");
            await ContributionService.SetPayerCoreAsync(db, organizationId, pending.Member.MemberId, payerMemberId, externalPayerId, cancellationToken, assignmentsLoaded: true);
            pending.Imported.Add(choice.Choice == "self" ? "Selbstzahlung bestätigt" : "Zahler zugeordnet");
        }
        foreach (var pending in pendingPayers)
        {
            var selfHolderOnly = pending.PayerIsSelf && pending.PayerHolderIsSelf && !pending.Values.Any(item =>
                item.Key.StartsWith("Abweichender Zahler ", StringComparison.OrdinalIgnoreCase) &&
                !item.Key.Equals("Abweichender Zahler Kontoinhaber", StringComparison.OrdinalIgnoreCase) &&
                IsFinancialField(item.Key) && !string.IsNullOrWhiteSpace(item.Value));
            if (pending.Decision.Payment is not null)
                DfbNetPaymentImporter.Apply(db, organizationId, pending.Member, pending.Values,
                    selfHolderOnly ? pending.Decision.Payment with { PayerBank = false } : pending.Decision.Payment,
                    pending.Imported, pending.Issues, today);
            var financialValues = pending.Values.Where(item => IsFinancialField(item.Key) && !string.IsNullOrWhiteSpace(item.Value) &&
                !(selfHolderOnly && item.Key.Equals("Abweichender Zahler Kontoinhaber", StringComparison.OrdinalIgnoreCase))).ToArray();
            if (financialValues.Any(item => !item.Key.StartsWith("Abweichender Zahler ", StringComparison.OrdinalIgnoreCase) &&
                    !item.Key.Contains("Mandat", StringComparison.OrdinalIgnoreCase) && !item.Key.Contains("Kontostand", StringComparison.OrdinalIgnoreCase)) &&
                pending.Decision.Payment?.MemberBank != true)
                pending.Issues.Add("Bankdaten des Mitglieds wurden nicht zur fachlichen Übernahme ausgewählt.");
            if (financialValues.Any(item => item.Key.StartsWith("Abweichender Zahler ", StringComparison.OrdinalIgnoreCase)) &&
                pending.Decision.Payment?.PayerBank != true)
                pending.Issues.Add("Bankdaten des abweichenden Zahlers wurden nicht zur fachlichen Übernahme ausgewählt.");
            if (financialValues.Any(item => item.Key.Contains("Mandat", StringComparison.OrdinalIgnoreCase)) &&
                pending.Decision.Payment?.Mandate != true)
                pending.Issues.Add("Das Mandat wurde nicht zur fachlichen Übernahme ausgewählt.");
        }
        db.ChangeTracker.AutoDetectChangesEnabled = true;
        db.AuditEntries.Add(new AuditEntry { AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            Action = "DfbNetImported", EntityType = "Import", EntityId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = $"DFBNet-Übernahme: {results.Count(item => item.MemberId != null)} Mitglieder, {results.Sum(item => item.Issues.Count)} offene Punkte." });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new DfbNetImportResponse(results.Count(item => item.MemberId != null), results.Sum(item => item.Issues.Count), results);
    }

    /// <summary>Übernimmt ausschließlich nichtleere und gültige Stammdaten aus der geprüften Zeile.</summary>
    private static void ApplyMember(DfbNetMemberPreview row, Dictionary<string, string> values, Member member, List<string> issues)
    {
        /// <summary>Liefert nur nichtleere Werte ohne erkannten Feldfehler.</summary>
        string? Value(string column) => values.TryGetValue(column, out var value) && !string.IsNullOrWhiteSpace(value) &&
            row.FieldIssues.All(issue => !string.Equals(issue.Column, column, StringComparison.OrdinalIgnoreCase)) &&
            (!column.Equals("Vorname", StringComparison.OrdinalIgnoreCase) || value.Trim().Length <= 100) &&
            (!column.Equals("Nachname", StringComparison.OrdinalIgnoreCase) || value.Trim().Length <= 100) &&
            (!column.Equals("E-Mail", StringComparison.OrdinalIgnoreCase) || value.Trim().Length <= 320) &&
            (!(column.Equals("Telefon", StringComparison.OrdinalIgnoreCase) || column.Equals("Mobil", StringComparison.OrdinalIgnoreCase)) || value.Trim().Length <= 100) ? value.Trim() : null;
        member.FirstName = Value("Vorname") ?? member.FirstName;
        member.LastName = Value("Nachname") ?? member.LastName;
        if (TryDate(Value("Geburtsdatum"), null, out var birth) && birth is not null) member.BirthDate = birth;
        member.Gender = MemberGender.Parse(Value("Geschlecht")) ?? member.Gender;
        var street = Value("Straße"); var city = Value("Ort"); var postalCode = Value("PLZ");
        if (street is not null || city is not null || postalCode is not null)
        {
            member.Address ??= new MemberAddress();
            member.Address.Street = street ?? member.Address.Street;
            member.Address.City = city ?? member.Address.City;
            member.Address.PostalCode = postalCode ?? member.Address.PostalCode;
        }
        member.PrimaryEmail = Value("E-Mail") ?? member.PrimaryEmail;
        member.Phone = Value("Telefon") ?? member.Phone;
        member.Mobile = Value("Mobil") ?? member.Mobile;
        if (row.PaysForOthers) member.PaysForOthers = true;
        var departmentEntry = row.Departments
            .Select(department => TryDate(department.Start, null, out var start) ? start : null)
            .Min();
        if (departmentEntry is not null) member.EntryDate = departmentEntry;
        else if (TryDate(Value("Eintrittsdatum"), null, out var entry) && entry is not null) member.EntryDate = entry;
        issues.AddRange(row.FieldIssues.Select(item => $"{item.Column}: {item.Message}"));
        foreach (var (column, limit) in new[] { ("Vorname", 100), ("Nachname", 100), ("E-Mail", 320), ("Telefon", 100), ("Mobil", 100) })
            if (values.TryGetValue(column, out var value) && value.Trim().Length > limit)
                issues.Add($"{column}: Der Wert ist zu lang.");
    }

    /// <summary>Übernimmt die getrennten Ehrungen der CSV-Spalte in den Katalog und ordnet sie dem Mitglied ohne Duplikate zu.</summary>
    private void ApplyImportedHonors(
        Guid organizationId,
        Member member,
        Dictionary<string, string> values,
        List<string> issues,
        List<Honor> honors,
        Dictionary<string, Honor> createdHonors)
    {
        if (!values.TryGetValue("Ehrungen", out var raw) || string.IsNullOrWhiteSpace(raw)) return;
        foreach (var value in ImportedHonors.Parse(raw))
        {
            var name = value.Trim();
            if (name.Length == 0) continue;
            if (name.Length > 200)
            {
                issues.Add($"Ehrungen: Der Wert „{name[..40]}…“ überschreitet 200 Zeichen und wurde nicht übernommen.");
                continue;
            }
            var honor = createdHonors.TryGetValue(name, out var known) ? known
                : honors.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (honor is null)
            {
                honor = new Honor
                {
                    HonorId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    Name = name,
                    FeeExemptionScope = "None",
                    IsActive = true
                };
                db.Honors.Add(honor);
                honors.Add(honor);
                createdHonors[name] = honor;
            }
            var exists = db.MemberHonors.Local.Any(item =>
                item.OrganizationId == organizationId && item.MemberId == member.MemberId && item.HonorId == honor.HonorId);
            if (exists) continue;
            db.MemberHonors.Add(new MemberHonor
            {
                MemberHonorId = Guid.NewGuid(),
                OrganizationId = organizationId,
                MemberId = member.MemberId,
                HonorId = honor.HonorId,
                AwardedAt = null
            });
        }
    }

    /// <summary>Berechnet einen an Datei, Konto und relevante Vereinsdaten gebundenen Prüfsummenwert.</summary>
    private async Task<string> FingerprintAsync(Guid organizationId, Guid actorId, byte[] file, CancellationToken cancellationToken)
    {
        var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.MemberId).Select(item => new { item.MemberId, item.MemberType, item.FirstName, item.LastName, item.BirthDate, item.Address, item.PrimaryEmail, item.Phone, item.Mobile, item.CustomFieldValues, item.EntryDate, item.ExitDate, item.Status, item.PaysForOthers, item.IsDeleted }).ToListAsync(cancellationToken);
        var honors = await db.Honors.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.HonorId).ToListAsync(cancellationToken);
        var memberHonors = await db.MemberHonors.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.MemberHonorId).ToListAsync(cancellationToken);
        var groups = await db.ContributionGroups.AsNoTracking().Where(item => item.OrganizationId == organizationId).OrderBy(item => item.ContributionGroupId).ToListAsync(cancellationToken);
        var assignments = await db.ContributionGroupAssignments.AsNoTracking().Where(item => item.OrganizationId == organizationId).OrderBy(item => item.ContributionGroupAssignmentId).ToListAsync(cancellationToken);
        var fields = await db.CustomFieldDefinitions.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.EntityType == "Member")
            .OrderBy(item => item.CustomFieldId).ToListAsync(cancellationToken);
        var recycleBin = await db.RecycleBinEntries.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.EntityType == "Member")
            .OrderBy(item => item.RecycleBinEntryId).Select(item => new { item.RecycleBinEntryId, item.EntityId, item.IsPermanentlyDeleted }).ToListAsync(cancellationToken);
        var drafts = await db.DfbNetImportDrafts.AsNoTracking().Where(item => item.OrganizationId == organizationId).OrderBy(item => item.DfbNetImportDraftId).ToListAsync(cancellationToken);
        var departments = await db.Groups.AsNoTracking().Where(item => item.OrganizationId == organizationId).OrderBy(item => item.GroupId).ToListAsync(cancellationToken);
        var departmentAssignments = await db.GroupAssignments.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.GroupAssignmentId).ToListAsync(cancellationToken);
        var payers = await db.ContributionPayerAssignments.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.MemberId).ToListAsync(cancellationToken);
        var externalPayers = await db.ExternalPayers.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.ExternalPayerId).ToListAsync(cancellationToken);
        var bankAccounts = await db.MemberBankAccounts.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.MemberBankAccountId).ToListAsync(cancellationToken);
        var mandates = await db.DirectDebitMandates.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.DirectDebitMandateId).ToListAsync(cancellationToken);
        var zone = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId).Select(item => item.TimeZone).SingleAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        var json = JsonSerializer.Serialize(new { organizationId, actorId, FileHash = Convert.ToHexString(SHA256.HashData(file)), members, honors, memberHonors, groups, assignments, fields, recycleBin, drafts, departments, departmentAssignments, payers, externalPayers, bankAccounts, mandates, zone, today });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>Ermittelt das heutige Datum in der Zeitzone des Vereins.</summary>
    private async Task<DateOnly> TodayAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var zone = await db.Organizations.Where(item => item.OrganizationId == organizationId).Select(item => item.TimeZone).SingleAsync(cancellationToken);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
    }

    /// <summary>Liest ein unterstütztes Quelldatum oder einen ausdrücklich vorgegebenen Standard.</summary>
    private static bool TryDate(string? value, DateOnly? fallback, out DateOnly? result)
    {
        if (string.IsNullOrWhiteSpace(value)) { result = fallback; return true; }
        if (DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        { result = parsed; return true; }
        result = null;
        return false;
    }

    /// <summary>Erkennt Quellfelder, deren fachliche Finanzübernahme noch aussteht.</summary>
    private static bool IsFinancialField(string column) =>
        new[] { "IBAN", "BIC", "Mandat", "Kontoinhaber", "Kontostand", "Kreditinstitut" }.Any(part => column.Contains(part, StringComparison.OrdinalIgnoreCase));

    /// <summary>Schaltet die automatische Änderungserkennung während der Massenübernahme ab und stellt sie danach wieder her.</summary>
    private sealed class AutoDetectChangesScope : IDisposable
    {
        private readonly WeVereinDbContext db;
        private readonly bool previous;

        /// <summary>Merkt den bisherigen Zustand und deaktiviert die automatische Erkennung für große Importläufe.</summary>
        public AutoDetectChangesScope(WeVereinDbContext db)
        {
            this.db = db;
            previous = db.ChangeTracker.AutoDetectChangesEnabled;
            db.ChangeTracker.AutoDetectChangesEnabled = false;
        }

        /// <summary>Stellt den ursprünglichen Zustand der Änderungserkennung wieder her.</summary>
        public void Dispose() => db.ChangeTracker.AutoDetectChangesEnabled = previous;
    }
}
