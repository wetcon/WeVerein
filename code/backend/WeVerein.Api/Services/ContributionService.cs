using System.ComponentModel.DataAnnotations;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Beitragsgruppen und verhindert widersprüchliche Zahlungszuordnungen.</summary>
public sealed class ContributionService(WeVereinDbContext db) : IContributionService
{
    /// <summary>Liefert alle Beitragsgruppen der Organisation in Namensreihenfolge.</summary>
    public async Task<IReadOnlyList<ContributionGroupResponse>> ListGroupsAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var groups = await db.ContributionGroups.AsNoTracking().Include(item => item.AgeTiers)
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name)
            .ToListAsync(cancellationToken);
        var groupNames = await db.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
        return groups.Select(group => GroupResponse(group, DepartmentName(groupNames, group.GroupId))).ToArray();
    }

    /// <summary>Legt eine validierte Beitragsgruppe an und protokolliert die Änderung.</summary>
    public async Task<ContributionGroupResponse> CreateGroupAsync(Guid organizationId, Guid actorId, ContributionGroupRequest request, CancellationToken cancellationToken)
    {
        ValidateGroup(request);
        var isFamilyContribution = request.IsFamilyContribution ?? false;
        ValidateFamilyLimits(request.MaxAdults, request.MaxPersonsUpTo18, isFamilyContribution, request.AnnualAmount);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        await EnsureUniqueNameAsync(organizationId, request.Name!.Trim(), null, cancellationToken);
        var group = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId,
            Name = request.Name.Trim(), AnnualAmount = request.AnnualAmount!.Value,
            Currency = request.Currency!, EntryRule = request.EntryRule!, IsActive = request.IsActive,
            Scope = request.Scope ?? "Main",
            IsMandatory = request.Scope == "Group" && (request.IsMandatory ?? false),
            IsFamilyContribution = isFamilyContribution,
            MaxAdults = request.MaxAdults,
            MaxPersonsUpTo18 = request.MaxPersonsUpTo18
        };
        foreach (var tier in BuildAgeTiers(organizationId, group.ContributionGroupId, request.AgeTiers))
            group.AgeTiers.Add(tier);
        db.ContributionGroups.Add(group);
        Audit(organizationId, actorId, group.ContributionGroupId, "ContributionGroupCreated", "Beitragsgruppe angelegt.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return GroupResponse(group);
    }

    /// <summary>Ändert eine Beitragsgruppe, ohne bestehende Rechnungen zu verändern.</summary>
    public async Task<ContributionGroupResponse?> UpdateGroupAsync(Guid organizationId, Guid actorId, Guid groupId, ContributionGroupRequest request, CancellationToken cancellationToken)
    {
        ValidateGroup(request);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var group = await db.ContributionGroups.Include(item => item.AgeTiers)
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ContributionGroupId == groupId, cancellationToken);
        if (group is null) return null;
        var isFamilyContribution = request.IsFamilyContribution ?? group.IsFamilyContribution;
        ValidateFamilyLimits(request.MaxAdults, request.MaxPersonsUpTo18, isFamilyContribution, request.AnnualAmount);
        await EnsureUniqueNameAsync(organizationId, request.Name!.Trim(), groupId, cancellationToken);
        group.Name = request.Name.Trim();
        group.AnnualAmount = request.AnnualAmount!.Value;
        group.Currency = request.Currency!;
        group.EntryRule = request.EntryRule!;
        group.IsActive = request.IsActive;
        var scope = request.Scope ?? group.Scope;
        if (group.Scope != "Group" && scope == "Group" && await db.ContributionGroupAssignments.AnyAsync(item =>
                item.OrganizationId == organizationId && item.ContributionGroupId == groupId &&
                item.GroupId == null, cancellationToken))
            throw new InvalidOperationException(
                "Die Beitragsgruppe kann nicht auf Gruppenbeitrag umgestellt werden, solange Mitglieder ohne Gruppe oder Abteilung zugeordnet sind.");
        group.Scope = scope;
        group.IsFamilyContribution = isFamilyContribution;
        group.MaxAdults = request.MaxAdults;
        group.MaxPersonsUpTo18 = request.MaxPersonsUpTo18;
        if (scope == "Main")
        {
            group.GroupId = null;
            group.IsMandatory = false;
        }
        else if (request.IsMandatory is not null)
        {
            group.IsMandatory = request.IsMandatory.Value;
        }
        if (request.AgeTiers is not null)
        {
            db.ContributionAgeTiers.RemoveRange(group.AgeTiers.ToArray());
            group.AgeTiers.Clear();
            await db.SaveChangesAsync(cancellationToken);
            foreach (var tier in BuildAgeTiers(organizationId, groupId, request.AgeTiers))
            {
                group.AgeTiers.Add(tier);
                db.ContributionAgeTiers.Add(tier);
            }
        }
        var incompleteAssignments = await db.ContributionGroupAssignments
            .Where(item => item.OrganizationId == organizationId && item.ContributionGroupId == groupId && item.AnnualAmountAtAssignment == null)
            .ToListAsync(cancellationToken);
        foreach (var assignment in incompleteAssignments)
        {
            assignment.AnnualAmountAtAssignment = group.AnnualAmount;
            assignment.EntryRuleAtAssignment = group.EntryRule;
            assignment.CurrencyAtAssignment = group.Currency;
        }
        Audit(organizationId, actorId, groupId, "ContributionGroupUpdated", "Beitragsgruppe geändert.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        var departmentName = group.GroupId is { } departmentId
            ? await db.Groups.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
                    item.GroupId == departmentId).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
            : null;
        return GroupResponse(group, departmentName);
    }

    /// <summary>Löscht eine Beitragsgruppe transaktional, sofern keine Mitgliedszuordnung darauf verweist.</summary>
    public async Task<bool> DeleteGroupAsync(Guid organizationId, Guid actorId, Guid groupId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var group = await db.ContributionGroups.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.ContributionGroupId == groupId, cancellationToken);
        if (group is null) return false;
        if (await db.ContributionGroupAssignments.AnyAsync(
            item => item.OrganizationId == organizationId && item.ContributionGroupId == groupId, cancellationToken))
            throw new InvalidOperationException("Die Beitragsgruppe kann nicht gelöscht werden, solange sie einem Mitglied zugeordnet ist.");
        if (group.GroupId is not null || await db.Groups.AnyAsync(
            item => item.OrganizationId == organizationId && item.ContributionGroupId == groupId, cancellationToken))
            throw new InvalidOperationException("Die Beitragsgruppe kann nicht gelöscht werden, solange sie einer Gruppe als Beitrag zugeordnet ist.");

        db.ContributionAgeTiers.RemoveRange(await db.ContributionAgeTiers
            .Where(item => item.OrganizationId == organizationId && item.ContributionGroupId == groupId)
            .ToListAsync(cancellationToken));
        db.ContributionGroups.Remove(group);
        Audit(organizationId, actorId, groupId, "ContributionGroupDeleted", "Beitragsgruppe gelöscht.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Liefert zeitliche Beitragszuordnungen und deren ersten Jahresbetrag.</summary>
    public async Task<IReadOnlyList<ContributionAssignmentResponse>?> ListAssignmentsAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var member = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted)
            .Select(item => new { item.BirthDate }).SingleOrDefaultAsync(cancellationToken);
        if (member is null) return null;
        var assignments = await db.ContributionGroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId)
            .ToListAsync(cancellationToken);
        var groupIds = assignments.Select(item => item.ContributionGroupId).Distinct().ToArray();
        var groups = await db.ContributionGroups.AsNoTracking().Include(item => item.AgeTiers)
            .Where(item => item.OrganizationId == organizationId && groupIds.Contains(item.ContributionGroupId))
            .ToListAsync(cancellationToken);
        var departmentGroupIds = assignments.Where(item => item.GroupId != null)
            .Select(item => item.GroupId!.Value).Distinct().ToArray();
        var departmentGroupNames = departmentGroupIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Groups.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && departmentGroupIds.Contains(item.GroupId))
                .ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
        return assignments
            .Select(assignment => new { assignment, group = groups.First(item => item.ContributionGroupId == assignment.ContributionGroupId) })
            .OrderBy(item => item.assignment.ValidFrom).ThenBy(item => item.group.Name)
            .Select(item => AssignmentResponse(
                item.assignment, item.group, member.BirthDate,
                item.assignment.GroupId is { } departmentGroupId &&
                departmentGroupNames.TryGetValue(departmentGroupId, out var departmentName) ? departmentName : null))
            .ToList();
    }

    /// <summary>Ordnet eine aktive Beitragsgruppe ab dem organisationsbezogenen heutigen Datum zu.</summary>
    public async Task<ContributionAssignmentResponse?> AssignAsync(
        Guid organizationId, Guid actorId, Guid memberId, Guid groupId, Guid? assignmentGroupId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var member = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted)
            .Select(item => new { item.BirthDate }).SingleOrDefaultAsync(cancellationToken);
        if (member is null) return null;
        var group = await ActiveGroupAsync(organizationId, groupId, cancellationToken);
        var assignmentGroup = await ResolveAssignmentGroupAsync(
            organizationId, group, assignmentGroupId, cancellationToken);
        var today = await TodayAsync(organizationId, cancellationToken);
        if (await db.ContributionGroupAssignments.AnyAsync(item => item.OrganizationId == organizationId && item.MemberId == memberId &&
            item.ContributionGroupId == groupId && item.GroupId == assignmentGroupId &&
            (item.ValidUntil == null || item.ValidUntil >= today), cancellationToken))
            throw new InvalidOperationException("Die Beitragsgruppe ist bereits zugeordnet oder vorgemerkt.");
        var assignment = new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = memberId, ContributionGroupId = groupId, GroupId = assignmentGroupId, ValidFrom = today,
            AnnualAmountAtAssignment = group.AnnualAmount, EntryRuleAtAssignment = group.EntryRule, CurrencyAtAssignment = group.Currency
        };
        db.ContributionGroupAssignments.Add(assignment);
        Audit(organizationId, actorId, memberId, "ContributionGroupAssigned", "Beitragsgruppe zugeordnet.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return AssignmentResponse(assignment, group, member.BirthDate, assignmentGroup?.Name);
    }

    /// <summary>Beendet die alte Zuordnung und plant die neue zum nächsten Jahresbeginn.</summary>
    public async Task<ContributionAssignmentResponse?> ChangeAsync(
        Guid organizationId, Guid actorId, Guid memberId, Guid fromGroupId, Guid toGroupId, Guid? assignmentGroupId,
        CancellationToken cancellationToken)
    {
        if (fromGroupId == toGroupId) throw new ArgumentException("Bitte wählen Sie eine andere Beitragsgruppe.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var member = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted)
            .Select(item => new { item.BirthDate }).SingleOrDefaultAsync(cancellationToken);
        if (member is null) return null;
        var today = await TodayAsync(organizationId, cancellationToken);
        var start = new DateOnly(today.Year + 1, 1, 1);
        var previous = await db.ContributionGroupAssignments.SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
            item.MemberId == memberId && item.ContributionGroupId == fromGroupId && item.ValidFrom <= today &&
            (item.ValidUntil == null || item.ValidUntil >= today), cancellationToken)
            ?? throw new InvalidOperationException("Die bisherige Beitragsgruppe ist nicht aktuell zugeordnet.");
        if (previous.ValidUntil is not null) throw new InvalidOperationException("Für die bisherige Beitragsgruppe ist bereits ein Ende vorgemerkt.");
        var group = await ActiveGroupAsync(organizationId, toGroupId, cancellationToken);
        var assignmentGroup = await ResolveAssignmentGroupAsync(
            organizationId, group, assignmentGroupId, cancellationToken);
        if (await db.ContributionGroupAssignments.AnyAsync(item => item.OrganizationId == organizationId && item.MemberId == memberId &&
            item.ContributionGroupId == toGroupId && item.GroupId == assignmentGroupId &&
            (item.ValidUntil == null || item.ValidUntil >= start), cancellationToken))
            throw new InvalidOperationException("Die neue Beitragsgruppe ist bereits zugeordnet oder vorgemerkt.");
        previous.ValidUntil = start.AddDays(-1);
        var assignment = new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = memberId, ContributionGroupId = toGroupId, GroupId = assignmentGroupId, ValidFrom = start, IsChange = true,
            AnnualAmountAtAssignment = group.AnnualAmount, EntryRuleAtAssignment = group.EntryRule, CurrencyAtAssignment = group.Currency
        };
        db.ContributionGroupAssignments.Add(assignment);
        Audit(organizationId, actorId, memberId, "ContributionGroupChangeScheduled", "Beitragsgruppenwechsel zum Jahresbeginn vorgemerkt.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return AssignmentResponse(assignment, group, member.BirthDate, assignmentGroup?.Name);
    }

    /// <summary>Validiert die bei einem Gruppenbeitrag zwingend gewählte Gruppe oder Abteilung.</summary>
    private async Task<Group?> ResolveAssignmentGroupAsync(
        Guid organizationId, ContributionGroup contributionGroup, Guid? assignmentGroupId,
        CancellationToken cancellationToken)
    {
        if (assignmentGroupId is null)
        {
            if (contributionGroup.Scope == "Group")
                throw new ArgumentException("Bei einem Gruppenbeitrag muss eine Gruppe oder Abteilung gewählt werden.");
            return null;
        }
        return await db.Groups.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.GroupId == assignmentGroupId.Value &&
                !item.IsDeleted && item.IsActive,
                cancellationToken)
            ?? throw new ArgumentException("Die gewählte Gruppe oder Abteilung ist nicht verfügbar.");
    }

    /// <summary>Liefert externe Zahler ohne Finanzinformationen.</summary>
    public async Task<IReadOnlyList<ExternalPayerResponse>> ListExternalPayersAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.ExternalPayers.AsNoTracking().Where(item => item.OrganizationId == organizationId).OrderBy(item => item.Name)
            .Select(item => new ExternalPayerResponse(item.ExternalPayerId, item.Name, item.Email, item.Phone, item.Address)).ToListAsync(cancellationToken);

    /// <summary>Legt einen externen Zahler nach Prüfung der Kontaktdaten an.</summary>
    public async Task<ExternalPayerResponse> CreateExternalPayerAsync(Guid organizationId, Guid actorId, ExternalPayerRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200) throw new ArgumentException("Der Name des externen Zahlers ist erforderlich und darf höchstens 200 Zeichen umfassen.");
        if (request.Email?.Length > 320 || request.Phone?.Length > 100 || request.Address?.Length > 1000)
            throw new ArgumentException("Eine Kontaktangabe ist zu lang.");
        if (!string.IsNullOrWhiteSpace(request.Email) && !new EmailAddressAttribute().IsValid(request.Email.Trim()))
            throw new ArgumentException("Die E-Mail-Adresse ist ungültig.");
        var payer = new ExternalPayer
        {
            ExternalPayerId = Guid.NewGuid(), OrganizationId = organizationId, Name = request.Name.Trim(),
            Email = Normalize(request.Email), Phone = Normalize(request.Phone), Address = Normalize(request.Address)
        };
        db.ExternalPayers.Add(payer);
        Audit(organizationId, actorId, payer.ExternalPayerId, "ExternalPayerCreated", "Externer Zahler angelegt.");
        await db.SaveChangesAsync(cancellationToken);
        return new ExternalPayerResponse(payer.ExternalPayerId, payer.Name, payer.Email, payer.Phone, payer.Address);
    }

    /// <summary>Liefert eine direkte Zahlendenzuordnung oder die implizite Selbstzahlung.</summary>
    public async Task<ContributionPayerResponse?> GetPayerAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        if (!await MemberExistsAsync(organizationId, memberId, cancellationToken)) return null;
        var assignment = await db.ContributionPayerAssignments.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        return new ContributionPayerResponse(memberId, assignment?.PayerMemberId, assignment?.ExternalPayerId);
    }

    /// <summary>Ändert die Zahlendenzuordnung transaktional und verhindert Zahlungsketten.</summary>
    public async Task<ContributionPayerResponse?> SetPayerAsync(Guid organizationId, Guid actorId, Guid memberId, ContributionPayerRequest request, CancellationToken cancellationToken)
    {
        if (request.PayerMemberId is not null && request.ExternalPayerId is not null)
            throw new ArgumentException("Bitte wählen Sie entweder ein zahlendes Mitglied oder einen externen Zahler.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        if (!await MemberExistsAsync(organizationId, memberId, cancellationToken)) return null;
        var payerMemberId = request.PayerMemberId == memberId ? null : request.PayerMemberId;
        await SetPayerCoreAsync(db, organizationId, memberId, payerMemberId, request.ExternalPayerId, cancellationToken);
        Audit(organizationId, actorId, memberId, "ContributionPayerChanged", "Zahlendenzuordnung geändert.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new ContributionPayerResponse(memberId, payerMemberId, request.ExternalPayerId);
    }

    /// <summary>Setzt oder ändert die Beitragsgruppe eines Mitglieds für eine Gruppe oder den Hauptverein.</summary>
    public async Task<GroupContributionResponse?> SetGroupContributionAsync(
        Guid organizationId,
        Guid actorId,
        Guid memberId,
        Guid groupId,
        Guid? contributionGroupId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        if (!await MemberExistsAsync(organizationId, memberId, cancellationToken)) return null;
        var group = await db.Groups.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId && !item.IsDeleted, cancellationToken);
        if (group is null) return null;
        var groupAssignment = await db.GroupAssignments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId && item.MemberId == memberId,
            cancellationToken);
        if (groupAssignment is null)
            throw new InvalidOperationException("Das Mitglied ist dieser Gruppe nicht zugeordnet.");
        ContributionGroup? contributionGroup = null;
        if (contributionGroupId is not null)
        {
            contributionGroup = await db.ContributionGroups.SingleOrDefaultAsync(
                item => item.OrganizationId == organizationId &&
                        item.ContributionGroupId == contributionGroupId.Value,
                cancellationToken)
                ?? throw new ArgumentException("Die gewählte Beitragsgruppe ist nicht verfügbar.");
            var expectedScope = group.IsMainGroup ? "Main" : "Group";
            if (contributionGroup.Scope != expectedScope)
                throw new ArgumentException(group.IsMainGroup
                    ? "Für den Hauptverein sind nur Beiträge für den Hauptverein auswählbar."
                    : "Für eine Gruppe oder Abteilung sind nur Gruppenbeiträge auswählbar.");
        }
        var today = await TodayAsync(organizationId, cancellationToken);
        var linked = await db.ContributionGroupAssignments
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId &&
                           item.GroupId == groupId)
            .OrderByDescending(item => item.ValidFrom)
            .ToListAsync(cancellationToken);
        var current = linked.FirstOrDefault(item => item.ValidUntil is null || item.ValidUntil >= today);
        if (contributionGroup is null)
        {
            if (current is not null)
            {
                db.ContributionGroupAssignments.Remove(current);
                Audit(organizationId, actorId, memberId, "GroupContributionCleared", "Beitragsgruppe einer Gruppe entfernt.");
            }
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            return new GroupContributionResponse(memberId, groupId, null, null);
        }
        if (current is not null)
        {
            var changed = current.ContributionGroupId != contributionGroup.ContributionGroupId ||
                          current.AnnualAmountAtAssignment != contributionGroup.AnnualAmount ||
                          current.EntryRuleAtAssignment != contributionGroup.EntryRule ||
                          current.CurrencyAtAssignment != contributionGroup.Currency;
            current.ContributionGroupId = contributionGroup.ContributionGroupId;
            current.AnnualAmountAtAssignment = contributionGroup.AnnualAmount;
            current.EntryRuleAtAssignment = contributionGroup.EntryRule;
            current.CurrencyAtAssignment = contributionGroup.Currency;
            if (changed)
                Audit(organizationId, actorId, memberId, "GroupContributionChanged", "Beitragsgruppe einer Gruppe geändert.");
        }
        else
        {
            var start = linked.Count > 0 ? today : groupAssignment.ValidFrom ?? today;
            db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
            {
                ContributionGroupAssignmentId = Guid.NewGuid(),
                OrganizationId = organizationId,
                MemberId = memberId,
                GroupId = groupId,
                ContributionGroupId = contributionGroup.ContributionGroupId,
                ValidFrom = start,
                ValidUntil = groupAssignment.ValidUntil,
                AnnualAmountAtAssignment = contributionGroup.AnnualAmount,
                EntryRuleAtAssignment = contributionGroup.EntryRule,
                CurrencyAtAssignment = contributionGroup.Currency
            });
            Audit(organizationId, actorId, memberId, "GroupContributionAssigned", "Beitragsgruppe einer Gruppe zugeordnet.");
        }
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new GroupContributionResponse(
            memberId, groupId, contributionGroup.ContributionGroupId, contributionGroup.Name);
    }

    /// <summary>Prüft und ändert eine direkte Zahlerzuordnung innerhalb der bestehenden Schreibtransaktion.</summary>
    internal static async Task SetPayerCoreAsync(WeVereinDbContext db, Guid organizationId, Guid memberId,
        Guid? payerMemberId, Guid? externalPayerId, CancellationToken cancellationToken, bool assignmentsLoaded = false)
    {
        if (payerMemberId is not null && externalPayerId is not null)
            throw new ArgumentException("Bitte wählen Sie entweder ein zahlendes Mitglied oder einen externen Zahler.");
        if (payerMemberId == memberId) payerMemberId = null;
        if (payerMemberId is not null && !db.Members.Local.Any(item => item.OrganizationId == organizationId &&
            item.MemberId == payerMemberId && !item.IsDeleted) && !await db.Members.AnyAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == payerMemberId && !item.IsDeleted, cancellationToken))
            throw new ArgumentException("Das zahlende Mitglied ist in diesem Verein nicht verfügbar.");
        if (externalPayerId is not null && !db.ExternalPayers.Local.Any(item => item.OrganizationId == organizationId &&
            item.ExternalPayerId == externalPayerId) && !await db.ExternalPayers.AnyAsync(item =>
            item.OrganizationId == organizationId && item.ExternalPayerId == externalPayerId, cancellationToken))
            throw new ArgumentException("Der externe Zahler ist in diesem Verein nicht verfügbar.");
        if (!assignmentsLoaded)
            await db.ContributionPayerAssignments.Where(item => item.OrganizationId == organizationId).LoadAsync(cancellationToken);
        var assignments = db.ContributionPayerAssignments.Local.Where(item => item.OrganizationId == organizationId).ToList();
        if (payerMemberId is not null && assignments.Any(item => item.MemberId == payerMemberId))
            throw new ContributionPayerConflictException("Das zahlende Mitglied hat selbst einen abweichenden Zahler.");
        if ((payerMemberId is not null || externalPayerId is not null) &&
            assignments.Any(item => item.PayerMemberId == memberId))
            throw new ContributionPayerConflictException("Für dieses Mitglied bestehen bereits zahlende Zuordnungen; eine Zahlungskette ist nicht zulässig.");
        var assignment = assignments.SingleOrDefault(item => item.MemberId == memberId);
        if (payerMemberId is null && externalPayerId is null)
        {
            if (assignment is not null) db.ContributionPayerAssignments.Remove(assignment);
        }

        else
        {
            if (assignment is null)
            {
                assignment = new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = memberId };
                db.ContributionPayerAssignments.Add(assignment);
            }
            assignment.PayerMemberId = payerMemberId;
            assignment.ExternalPayerId = externalPayerId;
        }
    }

    /// <summary>Berechnet den ersten Jahresbetrag nach der gewählten Eintrittsregel.</summary>
    public static decimal FirstYearAmount(decimal annualAmount, string entryRule, DateOnly validFrom) => entryRule switch
    {
        "FullYear" => annualAmount,
        "MonthlyProrated" => Math.Round(annualAmount * (13 - validFrom.Month) / 12m, 2, MidpointRounding.AwayFromZero),
        "NextYear" => 0m,
        _ => throw new InvalidOperationException("Unbekannte Eintrittsregel.")
    };

    /// <summary>Validiert Pflichtangaben, Eintrittsregel und die lückenlose Altersstaffelung.</summary>
    private static void ValidateGroup(ContributionGroupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200) throw new ArgumentException("Ein Name mit höchstens 200 Zeichen ist erforderlich.");
        if (request.AnnualAmount is null || request.AnnualAmount < 0 || decimal.Round(request.AnnualAmount.Value, 2) != request.AnnualAmount.Value)
            throw new ArgumentException("Der Jahresbetrag muss nichtnegativ sein und höchstens zwei Nachkommastellen haben.");
        if (request.Currency != "EUR") throw new ArgumentException("Als Währung wird EUR benötigt.");
        if (request.EntryRule is not ("FullYear" or "MonthlyProrated" or "NextYear")) throw new ArgumentException("Bitte wählen Sie eine gültige Eintrittsregel.");
        if (request.Scope is not null && request.Scope is not ("Main" or "Group"))
            throw new ArgumentException("Bitte wählen Sie als Geltungsbereich Hauptverein oder Gruppe.");
        if (request.AgeTiers is null || request.AgeTiers.Count == 0) return;
        foreach (var tier in request.AgeTiers)
        {
            if (tier is null || tier.AgeFrom is null || tier.AgeFrom < 0)
                throw new ArgumentException("Für jede Altersstufe ist ein Von-Alter ab 0 erforderlich.");
            if (tier.AgeTo is { } ageTo && ageTo < tier.AgeFrom)
                throw new ArgumentException("Das Bis-Alter darf nicht vor dem Von-Alter liegen.");
            if (tier.AnnualAmount is null || tier.AnnualAmount < 0 || decimal.Round(tier.AnnualAmount.Value, 2) != tier.AnnualAmount.Value)
                throw new ArgumentException("Der Jahresbetrag einer Altersstufe muss nichtnegativ sein und höchstens zwei Nachkommastellen haben.");
        }
        var ordered = request.AgeTiers.OrderBy(tier => tier.AgeFrom).ToList();
        if (ordered[0].AgeFrom != 0) throw new ArgumentException("Die Altersstaffelung muss bei 0 beginnen.");
        for (var index = 0; index < ordered.Count; index++)
        {
            if (index < ordered.Count - 1)
            {
                if (ordered[index].AgeTo is null)
                    throw new ArgumentException("Nur die letzte Altersstufe darf ein offenes Ende haben.");
                if (ordered[index + 1].AgeFrom != ordered[index].AgeTo + 1)
                    throw new ArgumentException("Die Altersstufen müssen lückenlos und überschneidungsfrei aufeinander folgen.");
            }
            else if (ordered[index].AgeTo is not null)
            {
                throw new ArgumentException("Die letzte Altersstufe muss ein offenes Ende haben.");
            }
        }
    }

    /// <summary>Prüft Personengrenzen auf nichtnegative Werte und die Zulässigkeit am Familienbeitrag.</summary>
    private static void ValidateFamilyLimits(int? maxAdults, int? maxPersonsUpTo18, bool isFamilyContribution, decimal? annualAmount)
    {
        if (maxAdults < 0) throw new ArgumentException("MaxAdults darf nicht negativ sein.");
        if (maxPersonsUpTo18 < 0) throw new ArgumentException("MaxPersonsUpTo18 darf nicht negativ sein.");
        if ((maxAdults is not null || maxPersonsUpTo18 is not null) &&
            (!isFamilyContribution || annualAmount is null || annualAmount <= 0))
            throw new ArgumentException("Personengrenzen sind nur für Familienbeiträge mit einem Jahresbetrag größer als 0 zulässig.");
    }

    /** Erstellt die Altersstufen einer Beitragsgruppe in aufsteigender Reihenfolge. */
    private static IReadOnlyList<ContributionAgeTier> BuildAgeTiers(Guid organizationId, Guid groupId,
        IReadOnlyList<ContributionAgeTierRequest>? tiers) =>
        (tiers ?? []).OrderBy(tier => tier.AgeFrom).Select(tier => new ContributionAgeTier
        {
            ContributionAgeTierId = Guid.NewGuid(),
            OrganizationId = organizationId,
            ContributionGroupId = groupId,
            AgeFrom = tier.AgeFrom!.Value,
            AgeTo = tier.AgeTo,
            AnnualAmount = tier.AnnualAmount!.Value
        }).ToArray();

    /** Ermittelt das am 1. Januar des Beitragsjahres vollendete Lebensalter. */
    public static int AgeOnJanuaryFirst(DateOnly birthDate, int contributionYear) =>
        contributionYear - birthDate.Year - (birthDate.Month > 1 || birthDate.Day > 1 ? 1 : 0);

    /** Wählt den Stufenbetrag für das Mitglied oder den Grundbetrag ohne passende Stufe. */
    private static decimal ResolveAnnualAmount(ContributionGroupAssignment item, ContributionGroup group, DateOnly? birthDate)
    {
        if (group.AgeTiers.Count == 0) return item.AnnualAmountAtAssignment!.Value;
        if (birthDate is not { } birth) return item.AnnualAmountAtAssignment!.Value;
        var age = AgeOnJanuaryFirst(birth, item.ValidFrom.Year);
        var tier = group.AgeTiers.OrderBy(entry => entry.AgeFrom)
            .FirstOrDefault(entry => entry.AgeFrom <= age && (entry.AgeTo is null || age <= entry.AgeTo));
        return tier?.AnnualAmount ?? item.AnnualAmountAtAssignment!.Value;
    }

    /// <summary>Verhindert gleichnamige Beitragsgruppen innerhalb einer Organisation.</summary>
    private async Task EnsureUniqueNameAsync(Guid organizationId, string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        var groups = await db.ContributionGroups.Where(item => item.OrganizationId == organizationId && item.ContributionGroupId != exceptId)
            .Select(item => item.Name).ToListAsync(cancellationToken);
        if (groups.Any(value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Eine Beitragsgruppe mit diesem Namen existiert bereits.");
    }

    /// <summary>Prüft, ob ein nicht gelöschtes Mitglied zur Organisation gehört.</summary>
    private Task<bool> MemberExistsAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AnyAsync(item => item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted, cancellationToken);

    /// <summary>Liefert eine aktive Beitragsgruppe derselben Organisation samt Altersstufen.</summary>
    private async Task<ContributionGroup> ActiveGroupAsync(Guid organizationId, Guid groupId, CancellationToken cancellationToken) =>
        await db.ContributionGroups.Include(item => item.AgeTiers).SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ContributionGroupId == groupId && item.IsActive && item.AnnualAmount != null, cancellationToken)
        ?? throw new ArgumentException("Die gewählte Beitragsgruppe ist nicht aktiv oder nicht verfügbar.");

    /// <summary>Ermittelt das aktuelle Kalenderdatum in der Zeitzone des Vereins.</summary>
    private async Task<DateOnly> TodayAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var zone = await db.Organizations.Where(item => item.OrganizationId == organizationId).Select(item => item.TimeZone).SingleAsync(cancellationToken);
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone));
        return DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>Protokolliert eine fachliche Änderung ohne vertrauliche Finanzdaten.</summary>
    private void Audit(Guid organizationId, Guid actorId, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry { AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "Contribution", EntityId = entityId, Action = action, ChangeSummary = summary, OccurredAt = DateTimeOffset.UtcNow });

    /// <summary>Entfernt Leerzeichen aus optionalen Kontaktangaben.</summary>
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    /// <summary>Liefert den Namen einer Abteilung aus der organisationsgebundenen Zuordnung.</summary>
    private static string? DepartmentName(IReadOnlyDictionary<Guid, string> groupNames, Guid? groupId) =>
        groupId is { } id && groupNames.TryGetValue(id, out var name) ? name : null;

    /// <summary>Wandelt eine Beitragsgruppe einschließlich ihrer Altersstufen in eine API-Antwort um.</summary>
    private static ContributionGroupResponse GroupResponse(ContributionGroup item, string? departmentName = null) =>
        new(item.ContributionGroupId, item.Name, item.AnnualAmount, item.Currency, item.EntryRule, item.IsActive,
            item.AgeTiers.OrderBy(tier => tier.AgeFrom)
                .Select(tier => new ContributionAgeTierResponse(tier.AgeFrom, tier.AgeTo, tier.AnnualAmount)).ToArray(),
            item.Scope, item.GroupId, departmentName, item.IsMandatory, item.IsFamilyContribution,
            item.MaxAdults, item.MaxPersonsUpTo18);
    /// <summary>Wandelt eine Zuordnung einschließlich ihres nach Alter und Eintrittsregel berechneten Erstbeitrags um.</summary>
    private static ContributionAssignmentResponse AssignmentResponse(
        ContributionGroupAssignment item,
        ContributionGroup group,
        DateOnly? birthDate,
        string? departmentGroupName = null)
    {
        decimal? firstYearAmount = null;
        if (item.AnnualAmountAtAssignment is not null)
        {
            var baseAmount = ResolveAnnualAmount(item, group, birthDate);
            firstYearAmount = item.IsChange ? baseAmount : FirstYearAmount(baseAmount, item.EntryRuleAtAssignment, item.ValidFrom);
        }
        return new(item.ContributionGroupAssignmentId, group.ContributionGroupId, group.Name, item.ValidFrom, item.ValidUntil,
            firstYearAmount, item.CurrencyAtAssignment, item.GroupId, departmentGroupName);
    }
}

/// <summary>Signalisiert eine fachlich unzulässige Zahlungskette.</summary>
public sealed class ContributionPayerConflictException(string message) : InvalidOperationException(message);
