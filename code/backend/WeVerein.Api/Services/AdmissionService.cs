using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Aufnahmeformulare, öffentliche Einreichungen und die Bearbeitung von Aufnahmeanträgen.</summary>
public interface IAdmissionService
{
    /// <summary>Listet die Aufnahmeformulare der Organisation.</summary>
    Task<IReadOnlyList<AdmissionFormResponse>> ListFormsAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Liefert ein Aufnahmeformular der Organisation.</summary>
    Task<AdmissionFormResponse?> GetFormAsync(Guid organizationId, Guid formId, CancellationToken cancellationToken);
    /// <summary>Legt ein Aufnahmeformular an und prüft Felder sowie Veröffentlichung.</summary>
    Task<AdmissionFormResponse> CreateFormAsync(Guid organizationId, Guid actorId, AdmissionFormRequest request, CancellationToken cancellationToken);
    /// <summary>Ändert ein Aufnahmeformular und prüft die resultierende Konfiguration.</summary>
    Task<AdmissionFormResponse?> UpdateFormAsync(Guid organizationId, Guid actorId, Guid formId, AdmissionFormRequest request, CancellationToken cancellationToken);
    /// <summary>Liefert ein veröffentlichtes Formular ohne interne Daten für die öffentliche Einreichung.</summary>
    Task<PublicAdmissionFormResponse?> GetPublicFormAsync(Guid formId, CancellationToken cancellationToken);
    /// <summary>Validiert und speichert eine öffentliche Einreichung und protokolliert die Bestätigungsmail.</summary>
    Task<AdmissionSubmissionResponse?> SubmitAsync(Guid formId, AdmissionSubmissionRequest request, CancellationToken cancellationToken);
    /// <summary>Listet Aufnahmeanträge der Organisation, optional gefiltert nach Status.</summary>
    Task<IReadOnlyList<AdmissionRequestResponse>> ListRequestsAsync(Guid organizationId, string? status, CancellationToken cancellationToken);
    /// <summary>Nimmt einen offenen Aufnahmeantrag an und legt höchstens ein Mitgliederprofil an.</summary>
    Task<AdmissionRequestResponse?> ApproveRequestAsync(Guid organizationId, Guid actorId, Guid requestId, AdmissionDecisionRequest request, CancellationToken cancellationToken);
    /// <summary>Lehnt einen offenen Aufnahmeantrag ab, ohne eine Mitgliedschaft anzulegen.</summary>
    Task<AdmissionRequestResponse?> RejectRequestAsync(Guid organizationId, Guid actorId, Guid requestId, AdmissionDecisionRequest request, CancellationToken cancellationToken);
}

/// <summary>Enthält die unterstützten Aufnahmeformular-Felder und deren Eingaberegeln.</summary>
public static class AdmissionFieldCatalog
{
    /// <summary>Beschreibt ein unterstütztes Formularfeld mit Label, Eingabetyp und Maximallänge.</summary>
    public sealed record Definition(string Key, string Label, string Type, int MaxLength, bool IdentityField);

    /// <summary>Alle unterstützten Felder eines Online-Aufnahmeformulars.</summary>
    public static readonly IReadOnlyDictionary<string, Definition> All = new Dictionary<string, Definition>(StringComparer.Ordinal)
    {
        ["firstName"] = new("firstName", "Vorname", "text", 100, true),
        ["lastName"] = new("lastName", "Nachname", "text", 100, true),
        ["companyName"] = new("companyName", "Firma", "text", 200, true),
        ["birthDate"] = new("birthDate", "Geburtsdatum", "date", 10, false),
        ["primaryEmail"] = new("primaryEmail", "E-Mail-Adresse", "email", 320, true),
        ["phone"] = new("phone", "Telefon", "text", 100, false),
        ["mobile"] = new("mobile", "Mobil", "text", 100, false),
        ["street"] = new("street", "Straße", "text", 500, false),
        ["city"] = new("city", "Ort", "text", 200, false),
        ["postalCode"] = new("postalCode", "Postleitzahl", "text", 20, false),
        ["freeText"] = new("freeText", "Freitext", "textarea", 4000, false),
        ["iban"] = new("iban", "IBAN", "iban", 34, false),
        ["accountHolder"] = new("accountHolder", "Kontoinhaber", "text", 200, false),
        ["bic"] = new("bic", "BIC", "bic", 11, false),
        ["sepaMandateConsent"] = new("sepaMandateConsent", "Zustimmung als SEPA-Mandat", "checkbox", 5, false)
    };
}

/// <summary>Speichert Aufnahmeformulare und -anträge sowie deren öffentliche und administrative Nutzung.</summary>
public sealed class AdmissionService(
    WeVereinDbContext db,
    IEmailSender emailSender,
    INotificationEmailService? notifications = null) : IAdmissionService
{
    /// <summary>Listet die Aufnahmeformulare der Organisation alphabetisch.</summary>
    public async Task<IReadOnlyList<AdmissionFormResponse>> ListFormsAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var forms = await db.AdmissionForms.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name).ThenBy(item => item.AdmissionFormId)
            .ToListAsync(cancellationToken);
        var groupIds = forms.Where(item => item.TargetGroupId != null).Select(item => item.TargetGroupId!.Value).Distinct().ToArray();
        var groups = await db.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && groupIds.Contains(item.GroupId))
            .ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
        return forms.Select(item => ToResponse(item, item.TargetGroupId is { } id && groups.TryGetValue(id, out var name) ? name : null)).ToArray();
    }

    /// <summary>Liefert ein einzelnes Aufnahmeformular der Organisation.</summary>
    public async Task<AdmissionFormResponse?> GetFormAsync(Guid organizationId, Guid formId, CancellationToken cancellationToken)
    {
        var form = await db.AdmissionForms.AsNoTracking().SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.AdmissionFormId == formId, cancellationToken);
        if (form is null) return null;
        var targetName = form.TargetGroupId is { } groupId
            ? await db.Groups.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.GroupId == groupId)
                .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
            : null;
        return ToResponse(form, targetName);
    }

    /// <summary>Legt ein Formular an; eine Veröffentlichung erfordert mindestens ein Pflicht-Identitätsfeld.</summary>
    public async Task<AdmissionFormResponse> CreateFormAsync(
        Guid organizationId, Guid actorId, AdmissionFormRequest request, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var form = new AdmissionForm
        {
            AdmissionFormId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = "",
            CreatedAt = now,
            UpdatedAt = now
        };
        await ApplyFormRequestAsync(organizationId, form, request, cancellationToken);
        db.AdmissionForms.Add(form);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "AdmissionForm", EntityId = form.AdmissionFormId,
            Action = form.IsPublished ? "AdmissionFormPublished" : "AdmissionFormCreated",
            OccurredAt = now,
            ChangeSummary = form.IsPublished
                ? $"Aufnahmeformular veröffentlicht: {form.Name}"
                : $"Aufnahmeformular angelegt: {form.Name}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return (await GetFormAsync(organizationId, form.AdmissionFormId, cancellationToken))!;
    }

    /// <summary>Ändert ein Formular und protokolliert insbesondere den Wechsel in den veröffentlichten Zustand.</summary>
    public async Task<AdmissionFormResponse?> UpdateFormAsync(
        Guid organizationId, Guid actorId, Guid formId, AdmissionFormRequest request, CancellationToken cancellationToken)
    {
        var form = await db.AdmissionForms.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.AdmissionFormId == formId, cancellationToken);
        if (form is null) return null;
        var wasPublished = form.IsPublished;
        await ApplyFormRequestAsync(organizationId, form, request, cancellationToken);
        form.UpdatedAt = DateTimeOffset.UtcNow;
        var action = !wasPublished && form.IsPublished ? "AdmissionFormPublished" : "AdmissionFormUpdated";
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "AdmissionForm", EntityId = form.AdmissionFormId, Action = action,
            OccurredAt = form.UpdatedAt,
            ChangeSummary = action == "AdmissionFormPublished"
                ? $"Aufnahmeformular veröffentlicht: {form.Name}"
                : $"Aufnahmeformular geändert: {form.Name}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return await GetFormAsync(organizationId, formId, cancellationToken);
    }

    /// <summary>Liefert ein veröffentlichtes Formular mit ausschließlich öffentlichen Feldangaben.</summary>
    public async Task<PublicAdmissionFormResponse?> GetPublicFormAsync(Guid formId, CancellationToken cancellationToken)
    {
        var result = await (from form in db.AdmissionForms.AsNoTracking()
            join organization in db.Organizations.AsNoTracking() on form.OrganizationId equals organization.OrganizationId
            where form.AdmissionFormId == formId && form.IsPublished
            select new { form, organization.Name }).SingleOrDefaultAsync(cancellationToken);
        if (result is null) return null;
        var departments = await LoadAdmissionDepartmentsAsync(result.form.OrganizationId, cancellationToken);
        return new PublicAdmissionFormResponse(result.form.AdmissionFormId, result.form.Name,
            result.Name, ReadFields(result.form.Fields),
            departments.Select(item => new PublicDepartmentResponse(item.Department.GroupId, item.Department.Name,
                item.Contributions.Select(contribution => new PublicDepartmentContributionResponse(
                    contribution.ContributionGroupId, contribution.Name, contribution.AnnualAmount,
                    contribution.Currency, contribution.IsMandatory)).ToArray())).ToArray(),
            result.form.FreeText);
    }

    /// <summary>Validiert eine öffentliche Einreichung, legt genau einen Antrag an und versendet die Bestätigung.</summary>
    public async Task<AdmissionSubmissionResponse?> SubmitAsync(
        Guid formId, AdmissionSubmissionRequest request, CancellationToken cancellationToken)
    {
        var form = await (from item in db.AdmissionForms.AsNoTracking()
            join organization in db.Organizations.AsNoTracking() on item.OrganizationId equals organization.OrganizationId
            where item.AdmissionFormId == formId
            select new { Form = item, OrganizationName = organization.Name }).SingleOrDefaultAsync(cancellationToken);
        if (form is null || !form.Form.IsPublished) return null;
        var fields = ReadFields(form.Form.Fields);
        var supplied = request.Values ?? new Dictionary<string, string?>();
        var configuredKeys = fields.Select(field => field.Key).ToHashSet(StringComparer.Ordinal);
        var systemKeys = new HashSet<string>(StringComparer.Ordinal) { "departmentId", "departmentIds", "contributionConsent" };
        var unknown = supplied.Keys.FirstOrDefault(key => !configuredKeys.Contains(key) && !systemKeys.Contains(key));
        if (unknown is not null)
            throw new ArgumentException($"Das Feld '{unknown}' ist für dieses Formular nicht zulässig.");
        var normalized = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (!AdmissionFieldCatalog.All.TryGetValue(field.Key, out var definition))
                throw new ArgumentException($"Das Feld '{field.Key}' wird nicht unterstützt.");
            var raw = supplied.TryGetValue(field.Key, out var value) ? value?.Trim() : null;
            if (definition.Type == "checkbox")
            {
                var checkedValue = ParseCheckbox(raw, field.Label);
                if (field.Required && checkedValue != "true")
                    throw new ArgumentException($"Das Feld '{field.Label}' ist erforderlich.");
                normalized[field.Key] = checkedValue;
                continue;
            }
            if (field.Required && string.IsNullOrWhiteSpace(raw))
                throw new ArgumentException($"Das Feld '{field.Label}' ist erforderlich.");
            if (string.IsNullOrWhiteSpace(raw))
            {
                normalized[field.Key] = null;
                continue;
            }
            if (definition.Type == "iban")
            {
                var iban = NormalizeIban(raw);
                if (!DfbNetPaymentImporter.IsValidIban(iban))
                    throw new ArgumentException($"Das Feld '{field.Label}' enthält keine gültige IBAN.");
                normalized[field.Key] = iban;
                continue;
            }
            if (definition.Type == "bic")
            {
                var bic = raw.ToUpperInvariant();
                if (!IsValidBic(bic))
                    throw new ArgumentException($"Das Feld '{field.Label}' enthält keinen gültigen BIC.");
                normalized[field.Key] = bic;
                continue;
            }
            if (raw.Length > definition.MaxLength)
                throw new ArgumentException($"Das Feld '{field.Label}' überschreitet die zulässige Länge.");
            if (definition.Type == "email" &&
                (!MailAddress.TryCreate(raw, out var address) || !string.Equals(address.Address, raw, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"Das Feld '{field.Label}' enthält keine gültige E-Mail-Adresse.");
            if (definition.Type == "date" &&
                !DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new ArgumentException($"Das Feld '{field.Label}' enthält kein gültiges Datum.");
            normalized[field.Key] = raw;
        }
        var ibanValue = normalized.GetValueOrDefault("iban");
        var holderValue = normalized.GetValueOrDefault("accountHolder");
        var consent = normalized.GetValueOrDefault("sepaMandateConsent") == "true";
        if (consent && (string.IsNullOrWhiteSpace(ibanValue) || string.IsNullOrWhiteSpace(holderValue)))
            throw new ArgumentException("Für das SEPA-Mandat sind IBAN und Kontoinhaber erforderlich.");
        if (!consent)
        {
            if (normalized.ContainsKey("iban")) normalized["iban"] = null;
            if (normalized.ContainsKey("accountHolder")) normalized["accountHolder"] = null;
            if (normalized.ContainsKey("bic")) normalized["bic"] = null;
        }
        var departmentIds = ParseSelectedDepartmentIds(supplied);
        var departments = await LoadAdmissionDepartmentsAsync(form.Form.OrganizationId, cancellationToken);
        var departmentById = departments.ToDictionary(item => item.Department.GroupId);
        var selectedDepartments = new List<AdmissionDepartment>();
        foreach (var departmentId in departmentIds)
        {
            if (!departmentById.TryGetValue(departmentId, out var department))
                throw new ArgumentException("Eine gewählte Abteilung ist nicht verfügbar.");
            selectedDepartments.Add(department);
        }
        var selectedContributions = selectedDepartments.SelectMany(item => item.Contributions)
            .Select(item => item.ContributionGroupId).Distinct().ToArray();
        var contributionConsent = ParseCheckbox(
            supplied.TryGetValue("contributionConsent", out var contributionValue) ? contributionValue : null,
            "Beitragszustimmung");
        if (selectedContributions.Length > 0 && contributionConsent != "true")
            throw new ArgumentException(selectedContributions.Length == 1
                ? "Bitte bestätigen Sie den Beitrag der gewählten Abteilung."
                : "Bitte bestätigen Sie die Beiträge der gewählten Abteilungen.");
        normalized["departmentIds"] = string.Join(",", selectedDepartments.Select(item => item.Department.GroupId));
        normalized["contributionConsent"] = selectedContributions.Length > 0 ? contributionConsent : "false";

        var submissionKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        if (submissionKey?.Length > 100)
            throw new ArgumentException("Der Idempotenzschlüssel darf höchstens 100 Zeichen lang sein.");
        if (submissionKey is not null)
        {
            var existing = await db.AdmissionRequests.AsNoTracking().SingleOrDefaultAsync(
                item => item.OrganizationId == form.Form.OrganizationId && item.SubmissionKey == submissionKey,
                cancellationToken);
            if (existing is not null)
                return new AdmissionSubmissionResponse(existing.AdmissionRequestId, existing.Status, "Bereits eingegangen", true);
        }

        var now = DateTimeOffset.UtcNow;
        var admissionRequest = new AdmissionRequest
        {
            AdmissionRequestId = Guid.NewGuid(),
            OrganizationId = form.Form.OrganizationId,
            AdmissionFormId = form.Form.AdmissionFormId,
            TargetGroupId = selectedDepartments[0].Department.GroupId,
            DepartmentIds = JsonSerializer.Serialize(selectedDepartments.Select(item => item.Department.GroupId).ToArray()),
            MemberData = JsonSerializer.Serialize(normalized),
            SubmittedAt = now,
            Status = "Open",
            SubmissionKey = submissionKey
        };
        var email = normalized.TryGetValue("primaryEmail", out var emailValue) ? emailValue : null;
        var confirmationStatus = "Nicht erforderlich";
        db.AdmissionRequests.Add(admissionRequest);
        if (!string.IsNullOrWhiteSpace(email))
        {
            var defaultSubject = "Bestätigung Ihres Mitgliedsantrags";
            var defaultBody = $"Guten Tag,\r\n\r\nwir haben Ihren Mitgliedsantrag bei {form.OrganizationName} erhalten und prüfen ihn.\r\n" +
                $"Vorgangsnummer: {admissionRequest.AdmissionRequestId}\r\n\r\nMit freundlichen Grüßen\r\n{form.OrganizationName}";
            var values = NotificationPlaceholderValues.Create(form.OrganizationName, email);
            NotificationPlaceholderValues.SetPerson(values,
                normalized.GetValueOrDefault("firstName"), normalized.GetValueOrDefault("lastName"),
                normalized.GetValueOrDefault("companyName"), email);
            values["Vorgangsnummer"] = admissionRequest.AdmissionRequestId.ToString();
            var (subject, body) = notifications is null
                ? (defaultSubject, defaultBody)
                : await notifications.ResolveAsync(form.Form.OrganizationId, "AdmissionSubmissionConfirmation",
                    values, defaultSubject, defaultBody, cancellationToken);
            confirmationStatus = "Sent";
            string? error = null;
            try
            {
                await emailSender.SendAsync(form.Form.OrganizationId, email, subject, body, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                confirmationStatus = "Failed";
                error = exception.Message.Length <= 1000 ? exception.Message : exception.Message[..1000];
            }
            db.EmailLogs.Add(new EmailLog
            {
                EmailLogId = Guid.NewGuid(),
                OrganizationId = form.Form.OrganizationId,
                Module = "integrations",
                Recipient = email,
                Subject = subject,
                SentAt = now,
                Status = confirmationStatus,
                RelatedEntityType = "AdmissionRequest",
                RelatedEntityId = admissionRequest.AdmissionRequestId,
                Body = body,
                ErrorMessage = error
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        return new AdmissionSubmissionResponse(admissionRequest.AdmissionRequestId, admissionRequest.Status, confirmationStatus, false);
    }

    /// <summary>Listet Aufnahmeanträge mit optionalem Statusfilter und aufgelösten Anzeigenamen.</summary>
    public async Task<IReadOnlyList<AdmissionRequestResponse>> ListRequestsAsync(
        Guid organizationId, string? status, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(status) && status is not ("Open" or "Approved" or "Rejected"))
            throw new ArgumentException("Status muss Open, Approved oder Rejected sein.");
        var query = db.AdmissionRequests.AsNoTracking().Where(item => item.OrganizationId == organizationId);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(item => item.Status == status);
        var requests = await query.OrderByDescending(item => item.SubmittedAt).ThenBy(item => item.AdmissionRequestId)
            .ToListAsync(cancellationToken);
        return await ToResponsesAsync(organizationId, requests, cancellationToken);
    }

    /// <summary>Nimmt einen Antrag an, legt das Mitglied samt Hauptverein-Mitgliedschaft an und speichert die Entscheidung.</summary>
    public async Task<AdmissionRequestResponse?> ApproveRequestAsync(
        Guid organizationId, Guid actorId, Guid requestId, AdmissionDecisionRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var admissionRequest = await db.AdmissionRequests.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.AdmissionRequestId == requestId, cancellationToken);
        if (admissionRequest is null) return null;
        if (admissionRequest.Status != "Open")
            throw new InvalidOperationException("Der Aufnahmeantrag wurde bereits entschieden.");
        if (request.MainContributionGroupId is null || request.MainContributionGroupId == Guid.Empty)
            throw new ArgumentException("Bitte wählen Sie den Beitrag für den Hauptverein.");
        var mainContribution = await db.ContributionGroups.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionGroupId == request.MainContributionGroupId.Value &&
            item.Scope == "Main", cancellationToken);
        if (mainContribution is null)
            throw new ArgumentException("Der gewählte Beitrag für den Hauptverein ist nicht verfügbar.");
        var data = ParseMemberData(admissionRequest.MemberData);
        var firstName = Value(data, "firstName");
        var lastName = Value(data, "lastName");
        var companyName = Value(data, "companyName");
        var memberType = !string.IsNullOrWhiteSpace(companyName) && string.IsNullOrWhiteSpace(firstName) && string.IsNullOrWhiteSpace(lastName)
            ? "Company" : "Person";
        if (memberType == "Company" &&
            !await OrganizationSettings.AllowsOrganizationMembersAsync(db, organizationId, cancellationToken))
        {
            throw new InvalidOperationException("Organisationen sind als Mitglieder nicht zugelassen.");
        }
        var entryDate = request.EntryDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var member = new Member
        {
            MemberId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberType = memberType,
            FirstName = firstName,
            LastName = lastName,
            CompanyName = companyName,
            BirthDate = ParseDate(Value(data, "birthDate")),
            Address = new MemberAddress
            {
                Street = Value(data, "street"),
                City = Value(data, "city"),
                PostalCode = Value(data, "postalCode")
            },
            PrimaryEmail = Value(data, "primaryEmail"),
            Phone = Value(data, "phone"),
            Mobile = Value(data, "mobile"),
            EntryDate = entryDate,
            Status = "Active"
        };
        await MemberNumberAllocator.AssignAsync(db, member, cancellationToken);
        db.Members.Add(member);
        await MainGroupService.SynchronizeAsync(db, organizationId, member.MemberId, entryDate, null,
            cancellationToken, initializeContribution: false);
        var mainGroup = db.Groups.Local.FirstOrDefault(item => item.OrganizationId == organizationId &&
            item.IsMainGroup && !item.IsDeleted)
            ?? await MainGroupService.FindAsync(db, organizationId, cancellationToken);
        if (mainGroup is not null)
            await GroupContributionSync.SyncAsync(db, organizationId, member.MemberId, mainGroup.GroupId,
                mainContribution.ContributionGroupId, entryDate, null, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var departmentIds = ReadDepartmentIds(admissionRequest);
        var departmentGroups = departmentIds.Count == 0
            ? new List<Group>()
            : await db.Groups.Where(item => item.OrganizationId == organizationId &&
                departmentIds.Contains(item.GroupId) && !item.IsDeleted && !item.IsMainGroup)
                .ToListAsync(cancellationToken);
        var orderedDepartmentGroups = departmentIds
            .Select(id => departmentGroups.FirstOrDefault(group => group.GroupId == id))
            .Where(group => group is not null)
            .Select(group => group!)
            .ToList();
        var departmentNames = orderedDepartmentGroups.Select(group => group.Name).ToList();
        var memberGroupIds = JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? [];
        var departmentContributions = orderedDepartmentGroups.Count == 0
            ? new List<ContributionGroup>()
            : await db.ContributionGroups.AsNoTracking().Where(item =>
                    item.OrganizationId == organizationId && item.Scope == "Group" && item.IsActive)
                .OrderBy(item => item.Name).ThenBy(item => item.ContributionGroupId)
                .ToListAsync(cancellationToken);
        foreach (var group in orderedDepartmentGroups)
        {
            var existing = await db.GroupAssignments.AnyAsync(item => item.OrganizationId == organizationId &&
                item.GroupId == group.GroupId && item.MemberId == member.MemberId, cancellationToken);
            if (!existing)
            {
                db.GroupAssignments.Add(new GroupAssignment
                {
                    GroupAssignmentId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    GroupId = group.GroupId,
                    MemberId = member.MemberId,
                    ValidFrom = entryDate
                });
                if (!memberGroupIds.Contains(group.GroupId))
                {
                    memberGroupIds = memberGroupIds.Append(group.GroupId).ToArray();
                    member.GroupIds = JsonSerializer.Serialize(memberGroupIds);
                }
            }
            foreach (var contribution in departmentContributions.Where(item =>
                         item.GroupId == group.GroupId ||
                         (group.ContributionGroupId is { } legacyId && item.ContributionGroupId == legacyId)))
                await GroupContributionSync.SyncAsync(db, organizationId, member.MemberId, group.GroupId,
                    contribution.ContributionGroupId, entryDate, null, cancellationToken);
        }
        var iban = Value(data, "iban");
        var accountHolder = Value(data, "accountHolder");
        var bic = Value(data, "bic");
        string? mandateReference = null;
        if (!string.IsNullOrWhiteSpace(iban) && !string.IsNullOrWhiteSpace(accountHolder))
        {
            var bankAccount = new MemberBankAccount
            {
                MemberBankAccountId = Guid.NewGuid(),
                OrganizationId = organizationId,
                PayerMemberId = member.MemberId,
                ExternalPayerId = null,
                Iban = iban.ToUpperInvariant(),
                AccountHolder = accountHolder,
                Bic = string.IsNullOrWhiteSpace(bic) ? null : bic.ToUpperInvariant()
            };
            db.MemberBankAccounts.Add(bankAccount);
            member.HasNoBankAccount = false;
            if (Value(data, "sepaMandateConsent") == "true")
            {
                var reference = await CreateMandateReferenceAsync(organizationId, member, cancellationToken);
                mandateReference = reference;
                var grantedDate = DateOnly.FromDateTime(admissionRequest.SubmittedAt.UtcDateTime);
                var evidence = JsonSerializer.Serialize(new
                {
                    type = "OnlineSEPAMandate",
                    acceptedAt = admissionRequest.SubmittedAt,
                    accountHolder,
                    iban = bankAccount.Iban,
                    mandateReference = reference,
                    admissionRequestId = admissionRequest.AdmissionRequestId,
                    text = "Hiermit erteile ich dem Verein ein SEPA-Lastschriftmandat für meine Bankverbindung."
                });
                db.DirectDebitMandates.Add(new DirectDebitMandate
                {
                    DirectDebitMandateId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    PayerMemberId = member.MemberId,
                    ExternalPayerId = null,
                    MemberBankAccountId = bankAccount.MemberBankAccountId,
                    MandateReference = reference,
                    GrantedAt = grantedDate,
                    ValidFrom = grantedDate,
                    Status = "Active",
                    AuthorizationEvidence = evidence,
                    SourceIndicator = "Online",
                    RequiresReview = false
                });
            }
        }
        admissionRequest.Status = "Approved";
        admissionRequest.ReviewedBy = actorId;
        admissionRequest.ReviewedAt = now;
        admissionRequest.DecisionNote = NormalizeNote(request.Note);
        admissionRequest.MemberId = member.MemberId;
        await SendApprovalEmailAsync(organizationId, admissionRequest, member, mainContribution, departmentNames,
            mandateReference, cancellationToken);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "AdmissionRequest", EntityId = admissionRequest.AdmissionRequestId,
            Action = "AdmissionReviewed", OccurredAt = now,
            ChangeSummary = $"Mitgliedsantrag angenommen; Mitglied {member.MemberId} angelegt."
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await ToResponsesAsync(organizationId, [admissionRequest], cancellationToken)).Single();
    }

    /// <summary>Sendet nach der Übernahme eine Aufnahmebestätigung mit den freigegebenen Mitgliedsdaten und protokolliert den Versand.</summary>
    private async Task SendApprovalEmailAsync(
        Guid organizationId,
        AdmissionRequest admissionRequest,
        Member member,
        ContributionGroup mainContribution,
        IReadOnlyList<string> departmentNames,
        string? mandateReference,
        CancellationToken cancellationToken)
    {
        var email = member.PrimaryEmail;
        if (string.IsNullOrWhiteSpace(email)) return;
        var organizationName = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Name)
            .SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var memberName = !string.IsNullOrWhiteSpace(member.LastName) ? member.LastName
            : !string.IsNullOrWhiteSpace(member.CompanyName) ? member.CompanyName : "–";
        var firstName = string.IsNullOrWhiteSpace(member.FirstName) ? "–" : member.FirstName;
        var departments = departmentNames.Count == 0 ? "Keine" : string.Join(", ", departmentNames);
        var mandateLine = string.IsNullOrWhiteSpace(mandateReference) ? "" : $"Mandatsreferenz: {mandateReference}\r\n";
        var defaultSubject = $"Ihre Aufnahme als Mitglied bei {organizationName}";
        var defaultBody = $"Guten Tag,\r\n\r\nIhre Aufnahme als Mitglied bei {organizationName} wurde bestätigt.\r\n\r\n" +
            $"Name: {memberName}\r\n" +
            $"Vorname: {firstName}\r\n" +
            $"Mitgliedsnummer: {member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "–"}\r\n" +
            $"Beitrag: {mainContribution.Name}\r\n" +
            $"Abteilungen: {departments}\r\n" +
            mandateLine +
            $"\r\nMit freundlichen Grüßen\r\n{organizationName}";
        var values = NotificationPlaceholderValues.Create(organizationName, email);
        NotificationPlaceholderValues.SetMember(values, member);
        values["Beitrag"] = mainContribution.Name; values["Abteilungen"] = departments;
        values["Mandatsreferenz"] = mandateReference ?? "";
        var (subject, body) = notifications is null
            ? (defaultSubject, defaultBody)
            : await notifications.ResolveAsync(organizationId, "AdmissionApproval", values,
                defaultSubject, defaultBody, cancellationToken);
        var sentAt = DateTimeOffset.UtcNow;
        var status = "Sent";
        string? error = null;
        try
        {
            await emailSender.SendAsync(organizationId, email, subject, body, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            status = "Failed";
            error = exception.Message.Length <= 1000 ? exception.Message : exception.Message[..1000];
        }
        db.EmailLogs.Add(new EmailLog
        {
            EmailLogId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Module = "integrations",
            Recipient = email,
            Subject = subject,
            SentAt = sentAt,
            Status = status,
            RelatedEntityType = "AdmissionRequest",
            RelatedEntityId = admissionRequest.AdmissionRequestId,
            Body = body,
            ErrorMessage = error
        });
    }

    /// <summary>Lehnt einen Antrag ab und speichert Entscheider, Zeitpunkt sowie optionalen Hinweis.</summary>
    public async Task<AdmissionRequestResponse?> RejectRequestAsync(
        Guid organizationId, Guid actorId, Guid requestId, AdmissionDecisionRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var admissionRequest = await db.AdmissionRequests.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.AdmissionRequestId == requestId, cancellationToken);
        if (admissionRequest is null) return null;
        if (admissionRequest.Status != "Open")
            throw new InvalidOperationException("Der Aufnahmeantrag wurde bereits entschieden.");
        var now = DateTimeOffset.UtcNow;
        admissionRequest.Status = "Rejected";
        admissionRequest.ReviewedBy = actorId;
        admissionRequest.ReviewedAt = now;
        admissionRequest.DecisionNote = NormalizeNote(request.Note);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "AdmissionRequest", EntityId = admissionRequest.AdmissionRequestId,
            Action = "AdmissionReviewed", OccurredAt = now,
            ChangeSummary = "Mitgliedsantrag abgelehnt."
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await ToResponsesAsync(organizationId, [admissionRequest], cancellationToken)).Single();
    }

    /// <summary>Lädt aktive, für das Aufnahmeformular freigegebene Abteilungen samt ihren aktiven Gruppenbeiträgen.</summary>
    private async Task<IReadOnlyList<AdmissionDepartment>> LoadAdmissionDepartmentsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var groups = await db.Groups.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            item.IsActive && !item.IsDeleted && !item.IsMainGroup && item.ShowInAdmissionForm)
            .OrderBy(item => item.Name).ThenBy(item => item.GroupId).ToListAsync(cancellationToken);
        var contributions = await db.ContributionGroups.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.Scope == "Group" && item.IsActive)
            .OrderBy(item => item.Name).ThenBy(item => item.ContributionGroupId).ToListAsync(cancellationToken);
        return groups.Select(group => new AdmissionDepartment(group, contributions.Where(contribution =>
            contribution.GroupId == group.GroupId ||
            (group.ContributionGroupId is { } legacyId && contribution.ContributionGroupId == legacyId))
            .ToList())).ToList();
    }

    /// <summary>Speichert eine Abteilung zusammen mit den für die Formularauswahl sichtbaren Beiträgen.</summary>
    private sealed record AdmissionDepartment(Group Department, IReadOnlyList<ContributionGroup> Contributions);

    /// <summary>Wendet eine Formular-Anfrage an und prüft Name, Felder, Zielgruppe und Veröffentlichung.</summary>
    private async Task ApplyFormRequestAsync(Guid organizationId, AdmissionForm form, AdmissionFormRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? form.Name;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            throw new ArgumentException("Der Name des Aufnahmeformulars ist erforderlich und darf höchstens 200 Zeichen lang sein.");
        var fields = request.Fields is null ? ReadFields(form.Fields) : NormalizeFields(request.Fields);
        var isPublished = request.IsPublished ?? form.IsPublished;
        if (isPublished && !fields.Any(field => field.Required &&
            AdmissionFieldCatalog.All.TryGetValue(field.Key, out var definition) && definition.IdentityField))
            throw new ArgumentException("Ein veröffentlichtes Formular benötigt mindestens ein erforderliches Identitätsfeld.");
        if (request.TargetGroupId is { } targetGroupId &&
            !await db.Groups.AnyAsync(item => item.OrganizationId == organizationId && item.GroupId == targetGroupId &&
                !item.IsDeleted && !item.IsMainGroup, cancellationToken))
            throw new ArgumentException("Die gewählte Zielgruppe ist ungültig.");
        if (request.ConfirmationTemplateId is { } templateId &&
            !await db.EmailTemplates.AnyAsync(item => item.OrganizationId == organizationId && item.EmailTemplateId == templateId,
                cancellationToken))
            throw new ArgumentException("Die gewählte Bestätigungsvorlage ist ungültig.");
        if (request.FreeText is not null)
        {
            var freeText = request.FreeText.Trim();
            if (freeText.Length > 4000)
                throw new ArgumentException("Der Freitext des Formulars darf höchstens 4.000 Zeichen lang sein.");
            form.FreeText = freeText.Length == 0 ? null : freeText;
        }
        form.Name = name;
        form.Fields = JsonSerializer.Serialize(fields);
        if (request.TargetGroupId is not null || request.Name is not null || request.Fields is not null ||
            request.IsPublished is not null || request.ConfirmationTemplateId is not null)
        {
            if (request.TargetGroupId is not null || form.TargetGroupId is null) form.TargetGroupId = request.TargetGroupId;
            if (request.ConfirmationTemplateId is not null || form.ConfirmationTemplateId is null)
                form.ConfirmationTemplateId = request.ConfirmationTemplateId;
        }
        form.IsPublished = isPublished;
    }

    /// <summary>Normalisiert und validiert konfigurierte Felder gegen den unterstützten Feldkatalog.</summary>
    private static IReadOnlyList<AdmissionFormField> NormalizeFields(IReadOnlyList<AdmissionFormField> fields)
    {
        if (fields.Count is < 1 or > 30)
            throw new ArgumentException("Ein Aufnahmeformular benötigt zwischen 1 und 30 Felder.");
        var result = new List<AdmissionFormField>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            var key = field.Key?.Trim() ?? "";
            if (!AdmissionFieldCatalog.All.TryGetValue(key, out var definition))
                throw new ArgumentException($"Das Feld '{key}' wird nicht unterstützt.");
            if (!keys.Add(key))
                throw new ArgumentException($"Das Feld '{key}' ist doppelt konfiguriert.");
            var label = string.IsNullOrWhiteSpace(field.Label) ? definition.Label : field.Label.Trim();
            if (label.Length > 100)
                throw new ArgumentException("Feldbeschriftungen dürfen höchstens 100 Zeichen lang sein.");
            result.Add(new AdmissionFormField(key, label, field.Required, definition.Type));
        }
        return result;
    }

    /// <summary>Liest gespeicherte Felddefinitionen defensiv und liefert nur unterstützte Felder.</summary>
    private static IReadOnlyList<AdmissionFormField> ReadFields(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try
        {
            var fields = JsonSerializer.Deserialize<List<AdmissionFormField>>(value) ?? [];
            return fields.Select(field =>
            {
                if (AdmissionFieldCatalog.All.TryGetValue(field.Key, out var definition))
                    return new AdmissionFormField(field.Key, string.IsNullOrWhiteSpace(field.Label) ? definition.Label : field.Label,
                        field.Required, definition.Type);
                return field;
            }).ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Erzeugt die Antwort eines Verwaltungsformulars.</summary>
    private static AdmissionFormResponse ToResponse(AdmissionForm form, string? targetGroupName) =>
        new(form.AdmissionFormId, form.Name, ReadFields(form.Fields), form.TargetGroupId, targetGroupName,
            form.IsPublished, form.ConfirmationTemplateId, form.CreatedAt, form.UpdatedAt, form.FreeText);

    /// <summary>Löst Formular-, Gruppen- und Prüfernamen für Anträge auf.</summary>
    private async Task<IReadOnlyList<AdmissionRequestResponse>> ToResponsesAsync(
        Guid organizationId, IReadOnlyList<AdmissionRequest> requests, CancellationToken cancellationToken)
    {
        var formIds = requests.Where(item => item.AdmissionFormId != null).Select(item => item.AdmissionFormId!.Value).Distinct().ToArray();
        var departmentIdsByRequest = requests.ToDictionary(item => item.AdmissionRequestId, ReadDepartmentIds);
        var groupIds = requests.Where(item => item.TargetGroupId != null).Select(item => item.TargetGroupId!.Value)
            .Concat(departmentIdsByRequest.Values.SelectMany(ids => ids))
            .Distinct().ToArray();
        var reviewerIds = requests.Where(item => item.ReviewedBy != null).Select(item => item.ReviewedBy!.Value).Distinct().ToArray();
        var forms = await db.AdmissionForms.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && formIds.Contains(item.AdmissionFormId))
            .ToDictionaryAsync(item => item.AdmissionFormId, item => item.Name, cancellationToken);
        var groups = await db.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && groupIds.Contains(item.GroupId))
            .ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
        var reviewers = await db.Users.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && reviewerIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => string.IsNullOrWhiteSpace(item.Email) ? "Administration" : item.Email!, cancellationToken);
        return requests.Select(item =>
        {
            var departmentIds = departmentIdsByRequest[item.AdmissionRequestId];
            var departmentNames = departmentIds.Where(groups.ContainsKey).Select(id => groups[id]).ToArray();
            return new AdmissionRequestResponse(
                item.AdmissionRequestId,
                item.AdmissionFormId,
                item.AdmissionFormId is { } formId && forms.TryGetValue(formId, out var formName) ? formName : null,
                item.TargetGroupId,
                item.TargetGroupId is { } groupId && groups.TryGetValue(groupId, out var groupName) ? groupName : null,
                ParseMemberData(item.MemberData),
                item.SubmittedAt,
                item.Status,
                item.ReviewedBy,
                item.ReviewedBy is { } reviewerId && reviewers.TryGetValue(reviewerId, out var reviewerName) ? reviewerName : null,
                item.ReviewedAt,
                item.DecisionNote,
                item.MemberId,
                departmentIds,
                departmentNames);
        }).ToArray();
    }

    /// <summary>Parst gespeicherte Antragsdaten defensiv als Zeichenkettenwerte.</summary>
    private static IReadOnlyDictionary<string, string?> ParseMemberData(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return new Dictionary<string, string?>();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(value) ?? new Dictionary<string, string?>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string?>();
        }
    }

    /// <summary>Liefert einen getrimmten Wert aus den Antragsdaten.</summary>
    private static string? Value(IReadOnlyDictionary<string, string?> data, string key) =>
        data.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>Wandelt ein gespeichertes ISO-Datum defensiv in ein Datum um.</summary>
    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>Liest die gespeicherten Abteilungen eines Antrags und fällt bei älteren Anträgen auf die bisherige Zielgruppe zurück.</summary>
    private static IReadOnlyList<Guid> ReadDepartmentIds(AdmissionRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.DepartmentIds))
        {
            try
            {
                var stored = JsonSerializer.Deserialize<Guid[]>(request.DepartmentIds);
                if (stored is { Length: > 0 })
                    return stored.Where(id => id != Guid.Empty).Distinct().ToArray();
            }
            catch (JsonException)
            {
                // Beschädigte Altdaten fallen auf die bisherige Zielgruppe zurück.
            }
        }
        return request.TargetGroupId is { } legacyId && legacyId != Guid.Empty ? [legacyId] : [];
    }

    /// <summary>Liest eine oder mehrere gewählte Abteilungen aus der Einreichung und lehnt fehlende oder ungültige Angaben ab.</summary>
    private static IReadOnlyList<Guid> ParseSelectedDepartmentIds(IReadOnlyDictionary<string, string?> supplied)
    {
        var raw = supplied.TryGetValue("departmentIds", out var multiple) && !string.IsNullOrWhiteSpace(multiple)
            ? multiple
            : supplied.GetValueOrDefault("departmentId");
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("Bitte wählen Sie mindestens eine Abteilung.");
        var result = new List<Guid>();
        foreach (var part in raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = part.Trim().Trim('[', ']', '"');
            if (!Guid.TryParse(candidate, out var departmentId) || departmentId == Guid.Empty)
                throw new ArgumentException("Die Auswahl der Abteilungen ist ungültig.");
            if (!result.Contains(departmentId)) result.Add(departmentId);
        }
        if (result.Count == 0)
            throw new ArgumentException("Bitte wählen Sie mindestens eine Abteilung.");
        return result;
    }

    /// <summary>Normalisiert eine Checkbox-Eingabe auf die Werte true oder false.</summary>
    private static string ParseCheckbox(string? value, string fieldLabel)
    {
        var normalized = value?.Trim().ToLowerInvariant() ?? "";
        return normalized switch
        {
            "true" or "1" or "on" or "yes" => "true",
            "false" or "0" or "off" or "no" or "" => "false",
            _ => throw new ArgumentException($"Das Feld '{fieldLabel}' enthält keinen gültigen Wahrheitswert.")
        };
    }

    /// <summary>Normalisiert eine IBAN durch Entfernen von Leerzeichen und Großschreibung.</summary>
    private static string NormalizeIban(string value) =>
        string.Concat(value.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();

    /// <summary>Prüft das Format eines BIC mit 8 oder 11 Zeichen.</summary>
    private static bool IsValidBic(string value) =>
        value.Length is 8 or 11 && value.Take(6).All(character => character is >= 'A' and <= 'Z') &&
        value.Skip(6).All(char.IsAsciiLetterOrDigit);

    /// <summary>Erzeugt eine innerhalb der Organisation eindeutige Mandatsreferenz für ein neues Mitglied.</summary>
    private async Task<string> CreateMandateReferenceAsync(Guid organizationId, Member member, CancellationToken cancellationToken)
    {
        string reference;
        do
        {
            var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
            var memberPart = (member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? member.MemberId.ToString("N")[..8]).PadLeft(4, '0');
            if (memberPart.Length > 10) memberPart = memberPart[..10];
            reference = $"MP-{memberPart}-{suffix}";
        } while (await db.DirectDebitMandates.AnyAsync(item =>
            item.OrganizationId == organizationId && item.MandateReference == reference, cancellationToken));
        return reference;
    }

    /// <summary>Begrenzt und bereinigt den optionalen Entscheidungshinweis.</summary>
    private static string? NormalizeNote(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > 1000) throw new ArgumentException("Der Entscheidungshinweis darf höchstens 1.000 Zeichen lang sein.");
        return trimmed;
    }
}
