using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

using FileShare = System.IO.FileShare;

namespace WeVerein.Api.Services;

/// <summary>Erstellt den vollständigen XML-Export ausgewählter Mitglieder samt verknüpfter Kontakt-, Beitrags-, Zahler- und Finanzdaten.</summary>
public sealed class MemberXmlExportService(WeVereinDbContext db, string? tempDirectory = null) : IMemberXmlExportService
{
    private const int FormatVersion = 1;

    /// <summary>Erzeugt die XML-Datei vollständig in einer temporären Datei und protokolliert den Export ohne Inhalte.</summary>
    public async Task<Stream> ExportAsync(
        Guid organizationId,
        Guid actorId,
        IReadOnlyList<Member> selectedMembers,
        CancellationToken cancellationToken)
    {
        var directory = tempDirectory ?? Path.GetTempPath();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"weverein-export-{Guid.NewGuid():N}.tmp");
        try
        {
            var selectedIds = selectedMembers.Select(member => member.MemberId).Distinct().ToList();
            var selectedIdSet = selectedIds.ToHashSet();
            var payerAssignments = await db.ContributionPayerAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && selectedIds.Contains(item.MemberId))
                .ToListAsync(cancellationToken);
            var payerMemberIds = payerAssignments
                .Where(item => item.PayerMemberId is not null && !selectedIdSet.Contains(item.PayerMemberId.Value))
                .Select(item => item.PayerMemberId!.Value)
                .Distinct()
                .ToList();
            var payerMembers = payerMemberIds.Count == 0
                ? new List<Member>()
                : await db.Members.AsNoTracking()
                    .Where(member => member.OrganizationId == organizationId && !member.IsDeleted &&
                                     payerMemberIds.Contains(member.MemberId))
                    .ToListAsync(cancellationToken);
            var includedMembers = selectedMembers.Select(member => new ExportMember(member, true))
                .Concat(payerMembers.Select(member => new ExportMember(member, false)))
                .OrderByDescending(item => item.Selected)
                .ThenBy(item => item.Member.MemberNumber ?? long.MaxValue)
                .ThenBy(item => item.Member.MemberId)
                .ToList();
            var includedIds = includedMembers.Select(item => item.Member.MemberId).ToList();

            var allPayerAssignments = await db.ContributionPayerAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && includedIds.Contains(item.MemberId))
                .ToListAsync(cancellationToken);
            var payerAssignmentByMemberId = allPayerAssignments.ToDictionary(item => item.MemberId);
            var payingForOthersIds = await db.ContributionPayerAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.PayerMemberId != null &&
                               includedIds.Contains(item.PayerMemberId.Value))
                .Select(item => item.PayerMemberId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken);
            var externalPayerIds = allPayerAssignments
                .Where(item => item.ExternalPayerId is not null)
                .Select(item => item.ExternalPayerId!.Value)
                .Distinct()
                .ToList();
            var externalPayers = externalPayerIds.Count == 0
                ? new List<ExternalPayer>()
                : await db.ExternalPayers.AsNoTracking()
                    .Where(item => item.OrganizationId == organizationId &&
                                   externalPayerIds.Contains(item.ExternalPayerId))
                    .OrderBy(item => item.Name).ThenBy(item => item.ExternalPayerId)
                    .ToListAsync(cancellationToken);

            var memberships = await db.Memberships.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && includedIds.Contains(item.MemberId))
                .ToListAsync(cancellationToken);
            var membershipsByMember = memberships.GroupBy(item => item.MemberId)
                .ToDictionary(group => group.Key,
                    group => group.OrderBy(item => item.StartDate).ThenBy(item => item.MembershipId).ToList());
            var contributionGroups = await db.ContributionGroups.AsNoTracking().Include(item => item.AgeTiers)
                .Where(item => item.OrganizationId == organizationId)
                .ToListAsync(cancellationToken);
            var contributionGroupsById = contributionGroups.ToDictionary(item => item.ContributionGroupId);
            var contributionAssignments = await db.ContributionGroupAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && includedIds.Contains(item.MemberId))
                .ToListAsync(cancellationToken);
            var contributionAssignmentsByMember = contributionAssignments.GroupBy(item => item.MemberId)
                .ToDictionary(group => group.Key,
                    group => group.OrderBy(item => item.ValidFrom)
                        .ThenBy(item => item.ContributionGroupAssignmentId).ToList());
            var contacts = await db.Contacts.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.MemberId != null &&
                               includedIds.Contains(item.MemberId.Value))
                .ToListAsync(cancellationToken);
            var contactsByMember = contacts.GroupBy(item => item.MemberId!.Value)
                .ToDictionary(group => group.Key,
                    group => group.OrderBy(item => item.ContactId).ToList());
            var memberBankAccounts = await db.MemberBankAccounts.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.PayerMemberId != null &&
                               includedIds.Contains(item.PayerMemberId.Value))
                .ToListAsync(cancellationToken);
            var externalBankAccounts = externalPayerIds.Count == 0
                ? new List<MemberBankAccount>()
                : await db.MemberBankAccounts.AsNoTracking()
                    .Where(item => item.OrganizationId == organizationId && item.ExternalPayerId != null &&
                                   externalPayerIds.Contains(item.ExternalPayerId.Value))
                    .ToListAsync(cancellationToken);
            var allBankAccounts = memberBankAccounts.Concat(externalBankAccounts)
                .OrderBy(item => item.MemberBankAccountId).ToList();
            var memberMandates = await db.DirectDebitMandates.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.PayerMemberId != null &&
                               includedIds.Contains(item.PayerMemberId.Value))
                .ToListAsync(cancellationToken);
            var externalMandates = externalPayerIds.Count == 0
                ? new List<DirectDebitMandate>()
                : await db.DirectDebitMandates.AsNoTracking()
                    .Where(item => item.OrganizationId == organizationId && item.ExternalPayerId != null &&
                                   externalPayerIds.Contains(item.ExternalPayerId.Value))
                    .ToListAsync(cancellationToken);
            var allMandates = memberMandates.Concat(externalMandates)
                .OrderBy(item => item.DirectDebitMandateId).ToList();
            var groupAssignments = await db.GroupAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.MemberId != null &&
                               includedIds.Contains(item.MemberId.Value))
                .ToListAsync(cancellationToken);
            var memberGroupIds = includedMembers.ToDictionary(
                item => item.Member.MemberId,
                item => ParseGuidArray(item.Member.GroupIds));
            var membershipGroupIds = memberships.ToDictionary(
                item => item.MembershipId,
                item => ParseGuidArray(item.GroupIds));
            var allGroupIds = groupAssignments.Select(item => item.GroupId)
                .Concat(memberGroupIds.Values.SelectMany(ids => ids))
                .Concat(membershipGroupIds.Values.SelectMany(ids => ids))
                .Distinct()
                .ToList();
            var groupNames = allGroupIds.Count == 0
                ? new Dictionary<Guid, string>()
                : await db.Groups.AsNoTracking()
                    .Where(item => item.OrganizationId == organizationId && allGroupIds.Contains(item.GroupId))
                    .ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
            var mainGroupIds = await db.Groups.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.IsMainGroup)
                .ToDictionaryAsync(item => item.OrganizationId, item => item.GroupId, cancellationToken);
            var customFieldDefinitions = await db.CustomFieldDefinitions.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.EntityType == "Member" && !item.IsDeleted)
                .OrderBy(item => item.SortOrder).ThenBy(item => item.Label).ThenBy(item => item.CustomFieldId)
                .ToListAsync(cancellationToken);
            var honorRows = await (from assignment in db.MemberHonors.AsNoTracking()
                join honor in db.Honors.AsNoTracking()
                    on new { assignment.OrganizationId, assignment.HonorId } equals new { honor.OrganizationId, honor.HonorId }
                where assignment.OrganizationId == organizationId && includedIds.Contains(assignment.MemberId)
                select new { assignment.MemberId, honor.Name }).ToListAsync(cancellationToken);
            var honorsByMember = honorRows.GroupBy(item => item.MemberId)
                .ToDictionary(group => group.Key,
                    group => group.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList());

            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var settings = new XmlWriterSettings
                {
                    Async = true,
                    Encoding = new UTF8Encoding(false),
                    Indent = true,
                    CloseOutput = false
                };
                await using var writer = XmlWriter.Create(file, settings);
                await writer.WriteStartDocumentAsync();
                await writer.WriteStartElementAsync(null, "MembersExport", null);
                writer.WriteAttributeString("formatVersion", FormatVersion.ToString(CultureInfo.InvariantCulture));
                writer.WriteAttributeString("generatedAt", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                await writer.WriteStartElementAsync(null, "Members", null);
                foreach (var included in includedMembers)
                    await WriteMemberAsync(writer, included, payingForOthersIds.Contains(included.Member.MemberId),
                        membershipsByMember, membershipGroupIds, contributionAssignmentsByMember, contributionGroupsById,
                        payerAssignmentByMemberId, allBankAccounts, allMandates, contactsByMember, groupAssignments,
                        memberGroupIds, groupNames, mainGroupIds, customFieldDefinitions, honorsByMember);
                await writer.WriteEndElementAsync();
                await writer.WriteStartElementAsync(null, "ExternalPayers", null);
                foreach (var externalPayer in externalPayers)
                {
                    await writer.WriteStartElementAsync(null, "ExternalPayer", null);
                    writer.WriteAttributeString("externalPayerId", externalPayer.ExternalPayerId.ToString());
                    await WriteElementAsync(writer, "Name", externalPayer.Name);
                    await WriteElementAsync(writer, "Email", externalPayer.Email);
                    await WriteElementAsync(writer, "Phone", externalPayer.Phone);
                    await WriteElementAsync(writer, "Address", externalPayer.Address);
                    await WriteBankAccountsAsync(writer,
                        allBankAccounts.Where(item => item.ExternalPayerId == externalPayer.ExternalPayerId));
                    await WriteMandatesAsync(writer,
                        allMandates.Where(item => item.ExternalPayerId == externalPayer.ExternalPayerId));
                    await writer.WriteEndElementAsync();
                }
                await writer.WriteEndElementAsync();
                await writer.WriteEndElementAsync();
                await writer.WriteEndDocumentAsync();
                await writer.FlushAsync();
                await file.FlushAsync(cancellationToken);
            }

            db.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AdministratorId = actorId,
                Action = "MemberXmlExported",
                EntityType = "MemberExport",
                EntityId = Guid.NewGuid(),
                OccurredAt = DateTimeOffset.UtcNow,
                ChangeSummary = $"XML-Export für {selectedMembers.Count} ausgewählte Mitglieder erstellt."
            });
            await db.SaveChangesAsync(cancellationToken);

            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.DeleteOnClose);
        }
        catch (OperationCanceledException)
        {
            TryDelete(path);
            throw;
        }
        catch (Exception exception)
        {
            TryDelete(path);
            throw new MemberExportException(
                "Der XML-Export konnte nicht vollständig erstellt werden. Es wurde keine Datei bereitgestellt.",
                exception);
        }
    }

    /// <summary>Schreibt ein enthaltenes Mitglied mit allen verknüpften Daten in die feste XML-Struktur.</summary>
    private static async Task WriteMemberAsync(
        XmlWriter writer,
        ExportMember included,
        bool paysForOthers,
        IReadOnlyDictionary<Guid, List<Membership>> membershipsByMember,
        IReadOnlyDictionary<Guid, Guid[]> membershipGroupIds,
        IReadOnlyDictionary<Guid, List<ContributionGroupAssignment>> contributionAssignmentsByMember,
        IReadOnlyDictionary<Guid, ContributionGroup> contributionGroupsById,
        IReadOnlyDictionary<Guid, ContributionPayerAssignment> payerAssignmentByMemberId,
        IReadOnlyList<MemberBankAccount> allBankAccounts,
        IReadOnlyList<DirectDebitMandate> allMandates,
        IReadOnlyDictionary<Guid, List<Contact>> contactsByMember,
        IReadOnlyList<GroupAssignment> groupAssignments,
        IReadOnlyDictionary<Guid, Guid[]> memberGroupIds,
        IReadOnlyDictionary<Guid, string> groupNames,
        IReadOnlyDictionary<Guid, Guid> mainGroupIds,
        IReadOnlyList<CustomFieldDefinition> customFieldDefinitions,
        IReadOnlyDictionary<Guid, List<string>> honorsByMember)
    {
        var member = included.Member;
        await writer.WriteStartElementAsync(null, "Member", null);
        writer.WriteAttributeString("memberId", member.MemberId.ToString());
        writer.WriteAttributeString("selected", included.Selected ? "true" : "false");
        await WriteElementAsync(writer, "MemberNumber", member.MemberNumber?.ToString(CultureInfo.InvariantCulture));
        await WriteElementAsync(writer, "MemberType", member.MemberType);
        await WriteElementAsync(writer, "FirstName", member.FirstName);
        await WriteElementAsync(writer, "LastName", member.LastName);
        await WriteElementAsync(writer, "CompanyName", member.CompanyName);
        await WriteElementAsync(writer, "BirthDate", FormatDate(member.BirthDate));
        await WriteElementAsync(writer, "Gender", member.Gender);
        await writer.WriteStartElementAsync(null, "Address", null);
        await WriteElementAsync(writer, "Street", member.Address?.Street);
        await WriteElementAsync(writer, "City", member.Address?.City);
        await WriteElementAsync(writer, "PostalCode", member.Address?.PostalCode);
        await writer.WriteEndElementAsync();
        await WriteElementAsync(writer, "PrimaryEmail", member.PrimaryEmail);
        await WriteElementAsync(writer, "Phone", member.Phone);
        await WriteElementAsync(writer, "Mobile", member.Mobile);
        await WriteElementAsync(writer, "EntryDate", FormatDate(member.EntryDate));
        await WriteElementAsync(writer, "ExitDate", FormatDate(member.ExitDate));
        await WriteElementAsync(writer, "Status", member.Status);

        await writer.WriteStartElementAsync(null, "Honors", null);
        if (honorsByMember.TryGetValue(member.MemberId, out var memberHonors))
        {
            foreach (var honor in memberHonors.Where(honor => !string.IsNullOrWhiteSpace(honor)))
                await WriteElementAsync(writer, "Honor", honor);
        }
        await writer.WriteEndElementAsync();

        await writer.WriteStartElementAsync(null, "CustomFields", null);
        var customValues = ParseCustomFieldValues(member.CustomFieldValues);
        foreach (var definition in customFieldDefinitions)
        {
            if (!customValues.TryGetValue(definition.CustomFieldId, out var value) || value is null) continue;
            await writer.WriteStartElementAsync(null, "CustomField", null);
            writer.WriteAttributeString("customFieldId", definition.CustomFieldId.ToString());
            await WriteElementAsync(writer, "Label", definition.Label);
            await WriteElementAsync(writer, "FieldType", definition.FieldType);
            await WriteElementAsync(writer, "Value", value);
            await writer.WriteEndElementAsync();
        }
        await writer.WriteEndElementAsync();

        await WriteElementAsync(writer, "PaysForOthers", paysForOthers ? "true" : "false");
        await WriteElementAsync(writer, "HasNoBankAccount", member.HasNoBankAccount ? "true" : "false");

        await writer.WriteStartElementAsync(null, "Memberships", null);
        if (membershipsByMember.TryGetValue(member.MemberId, out var memberships))
        {
            foreach (var membership in memberships)
            {
                await writer.WriteStartElementAsync(null, "Membership", null);
                writer.WriteAttributeString("membershipId", membership.MembershipId.ToString());
                await WriteElementAsync(writer, "StartDate", FormatDate(membership.StartDate));
                await WriteElementAsync(writer, "EndDate", FormatDate(membership.EndDate));
                await WriteElementAsync(writer, "Status", membership.Status);
                await writer.WriteStartElementAsync(null, "GroupIds", null);
                foreach (var groupId in membershipGroupIds.TryGetValue(membership.MembershipId, out var membershipGroups)
                             ? membershipGroups
                             : Array.Empty<Guid>())
                    await WriteElementAsync(writer, "GroupId", groupId.ToString());
                await writer.WriteEndElementAsync();
                await WriteElementAsync(writer, "FeePlanId", membership.FeePlanId?.ToString());
                await writer.WriteEndElementAsync();
            }
        }
        await writer.WriteEndElementAsync();

        await writer.WriteStartElementAsync(null, "ContributionGroupAssignments", null);
        if (contributionAssignmentsByMember.TryGetValue(member.MemberId, out var assignments))
        {
            foreach (var assignment in assignments)
            {
                await writer.WriteStartElementAsync(null, "ContributionGroupAssignment", null);
                writer.WriteAttributeString("assignmentId", assignment.ContributionGroupAssignmentId.ToString());
                writer.WriteAttributeString("contributionGroupId", assignment.ContributionGroupId.ToString());
                if (assignment.GroupId is { } departmentGroupId)
                    writer.WriteAttributeString("groupId", departmentGroupId.ToString());
                await WriteElementAsync(writer, "ValidFrom", FormatDate(assignment.ValidFrom));
                await WriteElementAsync(writer, "ValidUntil", FormatDate(assignment.ValidUntil));
                await WriteElementAsync(writer, "AnnualAmountAtAssignment",
                    assignment.AnnualAmountAtAssignment?.ToString(CultureInfo.InvariantCulture));
                await WriteElementAsync(writer, "CurrencyAtAssignment", assignment.CurrencyAtAssignment);
                await WriteElementAsync(writer, "EntryRuleAtAssignment", assignment.EntryRuleAtAssignment);
                await WriteElementAsync(writer, "IsChange", FormatBool(assignment.IsChange));
                if (contributionGroupsById.TryGetValue(assignment.ContributionGroupId, out var contributionGroup))
                {
                    await writer.WriteStartElementAsync(null, "ContributionGroup", null);
                    writer.WriteAttributeString("contributionGroupId", contributionGroup.ContributionGroupId.ToString());
                    await WriteElementAsync(writer, "Name", contributionGroup.Name);
                    await WriteElementAsync(writer, "Scope", contributionGroup.Scope);
                    await WriteElementAsync(writer, "AnnualAmount",
                        contributionGroup.AnnualAmount?.ToString(CultureInfo.InvariantCulture));
                    await WriteElementAsync(writer, "Currency", contributionGroup.Currency);
                    await WriteElementAsync(writer, "EntryRule", contributionGroup.EntryRule);
                    await WriteElementAsync(writer, "IsActive", FormatBool(contributionGroup.IsActive));
                    await WriteElementAsync(writer, "CreatedFromDfbNet", FormatBool(contributionGroup.CreatedFromDfbNet));
                    await WriteElementAsync(writer, "SourceAmount",
                        contributionGroup.SourceAmount?.ToString(CultureInfo.InvariantCulture));
                    await WriteElementAsync(writer, "SourceInterval", contributionGroup.SourceInterval);
                    await writer.WriteStartElementAsync(null, "AgeTiers", null);
                    foreach (var tier in contributionGroup.AgeTiers.OrderBy(item => item.AgeFrom))
                    {
                        await writer.WriteStartElementAsync(null, "AgeTier", null);
                        writer.WriteAttributeString("ageFrom", tier.AgeFrom.ToString(CultureInfo.InvariantCulture));
                        if (tier.AgeTo is { } ageTo)
                            writer.WriteAttributeString("ageTo", ageTo.ToString(CultureInfo.InvariantCulture));
                        await WriteElementAsync(writer, "AnnualAmount", tier.AnnualAmount.ToString(CultureInfo.InvariantCulture));
                        await writer.WriteEndElementAsync();
                    }
                    await writer.WriteEndElementAsync();
                    await writer.WriteEndElementAsync();
                }
                await writer.WriteEndElementAsync();
            }
        }
        await writer.WriteEndElementAsync();

        await writer.WriteStartElementAsync(null, "PayerAssignment", null);
        if (payerAssignmentByMemberId.TryGetValue(member.MemberId, out var payerAssignment) &&
            payerAssignment.PayerMemberId is { } payerMemberId)
        {
            writer.WriteAttributeString("type", "Member");
            writer.WriteAttributeString("payerMemberId", payerMemberId.ToString());
        }
        else if (payerAssignment?.ExternalPayerId is { } externalPayerId)
        {
            writer.WriteAttributeString("type", "External");
            writer.WriteAttributeString("externalPayerId", externalPayerId.ToString());
        }
        else
        {
            writer.WriteAttributeString("type", "Self");
        }
        await writer.WriteEndElementAsync();

        await WriteBankAccountsAsync(writer,
            allBankAccounts.Where(item => item.PayerMemberId == member.MemberId));
        await WriteMandatesAsync(writer,
            allMandates.Where(item => item.PayerMemberId == member.MemberId));

        await writer.WriteStartElementAsync(null, "Contacts", null);
        if (contactsByMember.TryGetValue(member.MemberId, out var contacts))
        {
            foreach (var contact in contacts)
            {
                await writer.WriteStartElementAsync(null, "Contact", null);
                writer.WriteAttributeString("contactId", contact.ContactId.ToString());
                await WriteElementAsync(writer, "ContactType", contact.ContactType);
                await WriteElementAsync(writer, "FirstName", contact.FirstName);
                await WriteElementAsync(writer, "LastName", contact.LastName);
                await WriteElementAsync(writer, "CompanyName", contact.CompanyName);
                await WriteElementAsync(writer, "Email", contact.Email);
                await WriteElementAsync(writer, "Phone", contact.Phone);
                await WriteElementAsync(writer, "Address", contact.Address);
                await WriteElementAsync(writer, "Notes", contact.Notes);
                await writer.WriteEndElementAsync();
            }
        }
        await writer.WriteEndElementAsync();

        await writer.WriteStartElementAsync(null, "Groups", null);
        // Der Hauptverein bildet die Mitgliedschaft selbst ab und erscheint deshalb nicht als eigene
        // Gruppenzuordnung; seine Gültigkeit steht bereits in der Mitgliedschaftshistorie.
        var mainGroupId = mainGroupIds.TryGetValue(member.OrganizationId, out var organizationMainGroupId)
            ? organizationMainGroupId
            : (Guid?)null;
        var timedGroups = groupAssignments
            .Where(item => item.MemberId == member.MemberId && item.GroupId != mainGroupId)
            .ToDictionary(item => item.GroupId, item => (item.ValidFrom, item.ValidUntil));
        var legacyGroupIds = memberGroupIds.TryGetValue(member.MemberId, out var ids)
            ? ids
            : Array.Empty<Guid>();
        foreach (var groupId in legacyGroupIds.Where(id => !timedGroups.ContainsKey(id) && id != mainGroupId))
            timedGroups[groupId] = (null, null);
        foreach (var entry in timedGroups.OrderBy(item => groupNames.GetValueOrDefault(item.Key) ?? "",
                     StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Key))
        {
            await writer.WriteStartElementAsync(null, "Group", null);
            writer.WriteAttributeString("groupId", entry.Key.ToString());
            if (groupNames.TryGetValue(entry.Key, out var name))
                await WriteElementAsync(writer, "Name", name);
            await WriteElementAsync(writer, "ValidFrom", FormatDate(entry.Value.ValidFrom));
            await WriteElementAsync(writer, "ValidUntil", FormatDate(entry.Value.ValidUntil));
            await writer.WriteEndElementAsync();
        }
        await writer.WriteEndElementAsync();

        await writer.WriteEndElementAsync();
    }

    /// <summary>Schreibt die Bankverbindungen eines Zahlers in die XML-Struktur.</summary>
    private static async Task WriteBankAccountsAsync(XmlWriter writer, IEnumerable<MemberBankAccount> accounts)
    {
        await writer.WriteStartElementAsync(null, "BankAccounts", null);
        foreach (var account in accounts)
        {
            await writer.WriteStartElementAsync(null, "BankAccount", null);
            writer.WriteAttributeString("bankAccountId", account.MemberBankAccountId.ToString());
            await WriteElementAsync(writer, "AccountHolder", account.AccountHolder);
            await WriteElementAsync(writer, "Iban", account.Iban);
            await WriteElementAsync(writer, "Bic", account.Bic);
            await WriteElementAsync(writer, "BankName", account.BankName);
            await writer.WriteEndElementAsync();
        }
        await writer.WriteEndElementAsync();
    }

    /// <summary>Schreibt die SEPA-Mandate eines Zahlers in die XML-Struktur.</summary>
    private static async Task WriteMandatesAsync(XmlWriter writer, IEnumerable<DirectDebitMandate> mandates)
    {
        await writer.WriteStartElementAsync(null, "DirectDebitMandates", null);
        foreach (var mandate in mandates)
        {
            await writer.WriteStartElementAsync(null, "DirectDebitMandate", null);
            writer.WriteAttributeString("mandateId", mandate.DirectDebitMandateId.ToString());
            await WriteElementAsync(writer, "BankAccountId", mandate.MemberBankAccountId?.ToString());
            await WriteElementAsync(writer, "MandateReference", mandate.MandateReference);
            await WriteElementAsync(writer, "GrantedAt", FormatDate(mandate.GrantedAt));
            await WriteElementAsync(writer, "ValidFrom", FormatDate(mandate.ValidFrom));
            await WriteElementAsync(writer, "Status", mandate.Status);
            await WriteElementAsync(writer, "AuthorizationEvidence", mandate.AuthorizationEvidence);
            await WriteElementAsync(writer, "SourceIndicator", mandate.SourceIndicator);
            await WriteElementAsync(writer, "RequiresReview", FormatBool(mandate.RequiresReview));
            await writer.WriteEndElementAsync();
        }
        await writer.WriteEndElementAsync();
    }

    /// <summary>Schreibt ein optionales Textelement; fehlende Werte werden ausgelassen.</summary>
    private static async Task WriteElementAsync(XmlWriter writer, string name, string? value)
    {
        if (value is null) return;
        await writer.WriteStartElementAsync(null, name, null);
        await writer.WriteStringAsync(value);
        await writer.WriteEndElementAsync();
    }

    /// <summary>Formatiert ein optionales Datum als ISO-8601-Datum.</summary>
    private static string? FormatDate(DateOnly? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Formatiert einen Wahrheitswert für die XML-Ausgabe.</summary>
    private static string FormatBool(bool value) => value ? "true" : "false";

    /// <summary>Liest die gespeicherte JSON-Liste von Gruppenkennungen.</summary>
    private static Guid[] ParseGuidArray(string json) =>
        JsonSerializer.Deserialize<Guid[]>(json) ?? [];

    /// <summary>Liest die gespeicherte JSON-Liste von Ehrungen.</summary>
    private static string[] ParseStringArray(string json) =>
        JsonSerializer.Deserialize<string[]>(json) ?? [];

    /// <summary>Liest die gespeicherten individuellen Feldwerte eines Mitglieds.</summary>
    private static Dictionary<Guid, string?> ParseCustomFieldValues(string json) =>
        JsonSerializer.Deserialize<Dictionary<Guid, string?>>(json) ?? [];

    /// <summary>Löscht eine temporäre Exportdatei im Fehlerfall ohne eine Ausnahme zu überdecken.</summary>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Kapselt ein ausgewähltes oder als interner Zahler einbezogenes Mitglied.</summary>
    private sealed record ExportMember(Member Member, bool Selected);
}
