using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using System.Globalization;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt organisationsgebundene Lese-, Anlage- und Änderungsoperationen für Mitgliederprofile bereit.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/members")]
public sealed class MemberProfilesController(WeVereinDbContext dbContext) : ControllerBase
{
    /// <summary>Liefert die organisationsgebundenen Optionen für die Mitgliedsanlage und Filter.</summary>
    [HttpGet("options")]
    public async Task<ActionResult<MemberOptionsResponse>> GetOptions(CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        return Ok(new MemberOptionsResponse(
            await OrganizationSettings.AllowsOrganizationMembersAsync(dbContext, organizationId, cancellationToken)));
    }

    /// <summary>Liefert das nicht gelöschte Mitgliederprofil samt vollständiger Mitgliedschaftshistorie.</summary>
    [HttpGet("{memberId:guid}")]
    public async Task<ActionResult<MemberProfileResponse>> GetMember(
        Guid memberId,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId))
        {
            return Forbid();
        }

        var member = await dbContext.Members
            .AsNoTracking()
            .Include(item => item.Memberships)
            .SingleOrDefaultAsync(
                item => item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted,
                cancellationToken);
        if (member is null) return NotFound();
        await GroupContributionSync.DeriveGroupContributionsFromImportAsync(
            dbContext, organizationId, administratorId, memberId, cancellationToken);
        return Ok(await ToResponseAsync(member, cancellationToken));
    }

    /// <summary>Validiert und speichert ein neues Mitgliederprofil mit optionalen ersten Mitgliedschaften.</summary>
    [HttpPost]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<MemberProfileResponse>> CreateMember(
        MemberProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId))
        {
            return Forbid();
        }

        ValidateRequest(request, creating: true);
        await ValidateOrganizationMemberPolicyAsync(
            organizationId, request.MemberType, existingMemberType: null, cancellationToken);
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var member = new Member
        {
            MemberId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberType = request.MemberType!,
            FirstName = NormalizeOptional(request.FirstName),
            LastName = NormalizeOptional(request.LastName),
            CompanyName = NormalizeOptional(request.CompanyName),
            BirthDate = request.BirthDate,
            Gender = request.MemberType == "Person" ? NormalizeOptional(request.Gender) : null,
            Address = NormalizeAddress(request.Address),
            PrimaryEmail = NormalizeOptional(request.PrimaryEmail),
            Phone = NormalizeOptional(request.Phone),
            Mobile = NormalizeOptional(request.Mobile),
            EntryDate = request.EntryDate,
            ExitDate = request.ExitDate,
            Status = request.Status!,
            CustomFieldValues = JsonSerializer.Serialize(request.CustomFieldValues ?? new Dictionary<Guid, string?>()),
            HasNoBankAccount = request.HasNoBankAccount ?? false,
            EmailConsentStatus = request.EmailConsentStatus is "Granted" or "Revoked" ? request.EmailConsentStatus : "Unknown",
            AutomatedEmailsEnabled = request.AutomatedEmailsEnabled ?? false
        };
        await ValidateCustomFieldValuesAsync(
            organizationId, request.CustomFieldValues ?? new Dictionary<Guid, string?>(), cancellationToken);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        await using var transaction = await OrganizationWriteLock.BeginAsync(dbContext, organizationId, cancellationToken);
        await MemberNumberAllocator.AssignAsync(dbContext, member, cancellationToken);
        member.Memberships = (request.Memberships ?? [])
            .Select(membership => ToMembership(organizationId, member.MemberId, membership))
            .ToList();
        SynchronizeMemberStatus(member);
        dbContext.Members.Add(member);
        await MainGroupService.SynchronizeAsync(
            dbContext,
            organizationId,
            member.MemberId,
            ResolveEntryDate(member, null),
            ResolveExitDate(member, null),
            cancellationToken);
        AddAuditEntry(organizationId, administratorId, member.MemberId, "MemberCreated", "Member profile created");
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetMember),
            new { memberId = member.MemberId },
            await ToResponseAsync(member, cancellationToken));
    }

    /// <summary>Ändert Profilfelder und ergänzt Mitgliedschaftszeiträume, ohne die Historie zu entfernen.</summary>
    [HttpPatch("{memberId:guid}")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<MemberProfileResponse>> UpdateMember(
        Guid memberId,
        MemberProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId))
        {
            return Forbid();
        }

        var member = await dbContext.Members
            .Include(item => item.Memberships)
            .SingleOrDefaultAsync(
                item => item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted,
                cancellationToken);
        if (member is null)
        {
            return NotFound();
        }

        if (request.MemberType is null &&
            request.FirstName is null &&
            request.LastName is null &&
            request.CompanyName is null &&
            request.BirthDate is null &&
            request.Gender is null &&
            request.Address is null &&
            request.PrimaryEmail is null &&
            request.Phone is null &&
            request.Mobile is null &&
            request.EntryDate is null &&
            request.ExitDate is null &&
            request.Status is null &&
            request.Memberships is null &&
            request.HasNoBankAccount is null &&
            request.EmailConsentStatus is null &&
            request.AutomatedEmailsEnabled is null &&
            request.CustomFieldValues is null)
        {
            ModelState.AddModelError(nameof(request), "Provide at least one profile field to update.");
            return ValidationProblem(ModelState);
        }

        var mergedRequest = MergeRequest(member, request);
        ValidateRequest(mergedRequest, creating: false);
        await ValidateOrganizationMemberPolicyAsync(
            organizationId, mergedRequest.MemberType, member.MemberType, cancellationToken);
        var mergedCustomFieldValues = request.CustomFieldValues is null
            ? JsonSerializer.Deserialize<Dictionary<Guid, string?>>(member.CustomFieldValues) ?? []
            : request.CustomFieldValues.ToDictionary(pair => pair.Key, pair => pair.Value);
        await ValidateCustomFieldValuesAsync(organizationId, mergedCustomFieldValues, cancellationToken);
        DataQualityIssue? oldNumberIssue = null;
        if (request.ResolveOldNumberConflict)
        {
            var oldFields = await dbContext.CustomFieldDefinitions.AsNoTracking().Where(field =>
                field.OrganizationId == organizationId && field.EntityType == "Member" && !field.IsDeleted &&
                field.Label.ToLower() == "alte mitgliedsnummer").ToListAsync(cancellationToken);
            var oldField = oldFields.Count == 1 && oldFields[0].FieldType == "Text" ? oldFields[0] : null;
            oldNumberIssue = await dbContext.DataQualityIssues.SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.EntityType == "Member" && item.EntityId == memberId &&
                item.Code == "DfbNetOldNumberConflict" && !item.IsResolved, cancellationToken);
            if (oldField is null || request.CustomFieldValues?.ContainsKey(oldField.CustomFieldId) != true || oldNumberIssue is null)
                ModelState.AddModelError(nameof(request.ResolveOldNumberConflict), "Der Konflikt oder das bestätigte Freifeld ist nicht mehr verfügbar.");
        }
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var changedFields = new List<string>();
        IReadOnlyList<Membership>? pendingMemberships = null;
        AddChangedField(changedFields, nameof(member.MemberType), member.MemberType, mergedRequest.MemberType);
        AddChangedField(changedFields, nameof(member.FirstName), member.FirstName, NormalizeOptional(mergedRequest.FirstName));
        AddChangedField(changedFields, nameof(member.LastName), member.LastName, NormalizeOptional(mergedRequest.LastName));
        AddChangedField(changedFields, nameof(member.CompanyName), member.CompanyName, NormalizeOptional(mergedRequest.CompanyName));
        AddChangedField(changedFields, nameof(member.BirthDate), member.BirthDate, mergedRequest.BirthDate);
        AddChangedField(changedFields, nameof(member.Gender), member.Gender, NormalizeOptional(mergedRequest.Gender));
        AddChangedField(changedFields, nameof(member.PrimaryEmail), member.PrimaryEmail, NormalizeOptional(mergedRequest.PrimaryEmail));
        AddChangedField(changedFields, nameof(member.Phone), member.Phone, NormalizeOptional(mergedRequest.Phone));
        AddChangedField(changedFields, nameof(member.Mobile), member.Mobile, NormalizeOptional(mergedRequest.Mobile));
        AddChangedField(changedFields, nameof(member.EntryDate), member.EntryDate, mergedRequest.EntryDate);
        AddChangedField(changedFields, nameof(member.ExitDate), member.ExitDate, mergedRequest.ExitDate);
        AddChangedField(changedFields, nameof(member.Status), member.Status, mergedRequest.Status);
        AddChangedField(changedFields, nameof(member.HasNoBankAccount), member.HasNoBankAccount, mergedRequest.HasNoBankAccount ?? false);
        AddChangedField(changedFields, nameof(member.EmailConsentStatus), member.EmailConsentStatus, mergedRequest.EmailConsentStatus ?? "Unknown");
        AddChangedField(changedFields, nameof(member.AutomatedEmailsEnabled), member.AutomatedEmailsEnabled, mergedRequest.AutomatedEmailsEnabled ?? false);
        var updatedAddress = NormalizeAddress(mergedRequest.Address);
        AddChangedField(changedFields, "Address.Street", member.Address?.Street, updatedAddress?.Street);
        AddChangedField(changedFields, "Address.City", member.Address?.City, updatedAddress?.City);
        AddChangedField(changedFields, "Address.PostalCode", member.Address?.PostalCode, updatedAddress?.PostalCode);

        member.MemberType = mergedRequest.MemberType!;
        member.FirstName = NormalizeOptional(mergedRequest.FirstName);
        member.LastName = NormalizeOptional(mergedRequest.LastName);
        member.CompanyName = NormalizeOptional(mergedRequest.CompanyName);
        member.BirthDate = mergedRequest.BirthDate;
        member.Gender = NormalizeOptional(mergedRequest.Gender);
        member.Address = updatedAddress;
        member.PrimaryEmail = NormalizeOptional(mergedRequest.PrimaryEmail);
        member.Phone = NormalizeOptional(mergedRequest.Phone);
        member.Mobile = NormalizeOptional(mergedRequest.Mobile);
        var previousEntryDate = member.EntryDate;
        member.EntryDate = mergedRequest.EntryDate;
        member.ExitDate = mergedRequest.ExitDate;
        member.Status = mergedRequest.Status!;
        member.HasNoBankAccount = mergedRequest.HasNoBankAccount ?? false;
        member.EmailConsentStatus = mergedRequest.EmailConsentStatus is "Granted" or "Revoked" ? mergedRequest.EmailConsentStatus : "Unknown";
        member.AutomatedEmailsEnabled = mergedRequest.AutomatedEmailsEnabled ?? false;

        if (request.Memberships is not null)
        {
            changedFields.Add(nameof(member.Memberships));
            var additions = request.Memberships
                .Select(membership => ToMembership(organizationId, member.MemberId, membership))
                .ToList();
            dbContext.Memberships.AddRange(additions);
            foreach (var membership in additions)
            {
                AddAuditEntry(
                    organizationId,
                    administratorId,
                    member.MemberId,
                    "MembershipStarted",
                    $"Membership started {membership.StartDate}; end date {membership.EndDate?.ToString() ?? "open"}.");
            }
            SynchronizeMemberStatus(member);
            pendingMemberships = additions;
        }
        else if (member.Memberships.Count > 0)
        {
            SynchronizeMemberStatus(member);
        }

        if (request.EntryDate is not null && previousEntryDate is { } oldEntryDate &&
            member.EntryDate is { } newEntryDate && oldEntryDate != newEntryDate)
        {
            var aligned = member.Memberships.Concat(pendingMemberships ?? [])
                .FirstOrDefault(item => item.StartDate == oldEntryDate &&
                    (item.EndDate is null || item.EndDate >= newEntryDate));
            if (aligned is not null)
            {
                aligned.StartDate = newEntryDate;
                if (member.ExitDate is { } alignedExitDate)
                {
                    aligned.EndDate = alignedExitDate;
                    aligned.Status = "Ended";
                }
            }
        }

        var mainGroupExitDate = ResolveExitDate(member, pendingMemberships);
        if (mainGroupExitDate is { } exitDate)
        {
            await MainGroupService.EndMembershipAsync(
                dbContext, organizationId, member.MemberId, exitDate, cancellationToken);
        }
        await MainGroupService.SynchronizeAsync(
            dbContext,
            organizationId,
            member.MemberId,
            ResolveEntryDate(member, pendingMemberships),
            mainGroupExitDate,
            cancellationToken);
        if (request.CustomFieldValues is not null)
        {
            changedFields.Add(nameof(member.CustomFieldValues));
            member.CustomFieldValues = JsonSerializer.Serialize(mergedCustomFieldValues);
        }
        if (oldNumberIssue is not null)
        {
            oldNumberIssue.IsResolved = true;
            oldNumberIssue.ResolvedAt = DateTimeOffset.UtcNow;
            changedFields.Add("OldNumberConflictResolved");
        }

        AddAuditEntry(
            organizationId,
            administratorId,
            member.MemberId,
            "MemberUpdated",
            $"Updated fields: {string.Join(", ", changedFields)}");
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(await ToResponseAsync(member, cancellationToken));
    }

    /// <summary>Liest Organisations- und Administrator-ID aus den Claims der authentifizierten Sitzung.</summary>
    private bool TryGetScope(out Guid organizationId, out Guid administratorId)
    {
        var hasOrganization = Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId);
        var hasAdministrator = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out administratorId);
        return hasOrganization && hasAdministrator;
    }

    /// <summary>Prüft Pflichtfelder, E-Mail-Format und die zeitliche sowie statusbezogene Gültigkeit der Mitgliedschaften.</summary>
    private void ValidateRequest(MemberProfileRequest request, bool creating)
    {
        var memberType = request.MemberType;
        if (memberType is not ("Person" or "Company"))
        {
            ModelState.AddModelError(nameof(request.MemberType), "MemberType must be 'Person' or 'Company'.");
        }

        else if (memberType == "Person")
        {
            if (string.IsNullOrWhiteSpace(request.FirstName))
            {
                ModelState.AddModelError(nameof(request.FirstName), "FirstName is required for a person.");
            }

            if (string.IsNullOrWhiteSpace(request.LastName))
            {
                ModelState.AddModelError(nameof(request.LastName), "LastName is required for a person.");
            }
        }
        else if (string.IsNullOrWhiteSpace(request.CompanyName))
        {
            ModelState.AddModelError(nameof(request.CompanyName), "CompanyName is required for a company.");
        }

        if (memberType == "Person" && request.BirthDate is null)
        {
            ModelState.AddModelError(nameof(request.BirthDate), "BirthDate is required for a person.");
        }
        else if (memberType == "Company" && request.BirthDate is not null)
        {
            ModelState.AddModelError(nameof(request.BirthDate), "BirthDate is not applicable to a company.");
        }

        if (request.Gender is not (null or "" or "m" or "w" or "d"))
        {
            ModelState.AddModelError(nameof(request.Gender), "Gender must be m, w or d.");
        }

        if (request.Address is null)
        {
            ModelState.AddModelError(nameof(request.Address), "Address is required.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.Address.Street))
            {
                ModelState.AddModelError("Address.Street", "Address.Street is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Address.City))
            {
                ModelState.AddModelError("Address.City", "Address.City is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Address.PostalCode))
            {
                ModelState.AddModelError("Address.PostalCode", "Address.PostalCode is required.");
            }
        }

        if (creating && string.IsNullOrWhiteSpace(request.Status))
        {
            ModelState.AddModelError(nameof(request.Status), "Status is required.");
        }
        if (request.EmailConsentStatus is not null and not ("Unknown" or "Granted" or "Revoked"))
        {
            ModelState.AddModelError(nameof(request.EmailConsentStatus), "EmailConsentStatus must be Unknown, Granted or Revoked.");
        }

        if (request.PrimaryEmail is { Length: > 0 } email && !new EmailAddressAttribute().IsValid(email))
        {
            ModelState.AddModelError(nameof(request.PrimaryEmail), "PrimaryEmail must be a valid email address.");
        }

        if (request.FirstName?.Length > 100)
        {
            ModelState.AddModelError(nameof(request.FirstName), "FirstName cannot exceed 100 characters.");
        }

        if (request.LastName?.Length > 100)
        {
            ModelState.AddModelError(nameof(request.LastName), "LastName cannot exceed 100 characters.");
        }

        if (request.CompanyName?.Length > 200)
        {
            ModelState.AddModelError(nameof(request.CompanyName), "CompanyName cannot exceed 200 characters.");
        }

        if (request.PrimaryEmail?.Length > 320)
        {
            ModelState.AddModelError(nameof(request.PrimaryEmail), "PrimaryEmail cannot exceed 320 characters.");
        }
        if (request.Phone?.Length > 100) ModelState.AddModelError(nameof(request.Phone), "Phone cannot exceed 100 characters.");
        if (request.Mobile?.Length > 100) ModelState.AddModelError(nameof(request.Mobile), "Mobile cannot exceed 100 characters.");

        if (request.Status?.Length > 40)
        {
            ModelState.AddModelError(nameof(request.Status), "Status cannot exceed 40 characters.");
        }

        if (request.Memberships is null)
        {
            return;
        }

        for (var index = 0; index < request.Memberships.Count; index++)
        {
            var membership = request.Memberships[index];
            if (membership.StartDate is null)
            {
                ModelState.AddModelError($"Memberships[{index}].StartDate", "StartDate is required.");
            }

            if (membership.StartDate is { } startDate &&
                membership.EndDate is { } endDate && endDate < startDate)
            {
                ModelState.AddModelError($"Memberships[{index}].EndDate", "EndDate cannot be earlier than StartDate.");
            }

            if (string.Equals(membership.Status, "Ended", StringComparison.OrdinalIgnoreCase) &&
                membership.EndDate is null)
            {
                ModelState.AddModelError($"Memberships[{index}].EndDate", "EndDate is required for an ended membership.");
            }

            if (string.IsNullOrWhiteSpace(membership.Status) || membership.Status.Length > 40)
            {
                ModelState.AddModelError($"Memberships[{index}].Status", "Membership Status is required and cannot exceed 40 characters.");
            }
        }
    }

    /// <summary>Prüft, ob die Organisation den Wechsel oder die Anlage eines Organisationsmitglieds zulässt.</summary>
    private async Task ValidateOrganizationMemberPolicyAsync(
        Guid organizationId, string? memberType, string? existingMemberType, CancellationToken cancellationToken)
    {
        if (memberType != "Company" || existingMemberType == "Company") return;
        if (!await OrganizationSettings.AllowsOrganizationMembersAsync(dbContext, organizationId, cancellationToken))
        {
            ModelState.AddModelError(
                nameof(MemberProfileRequest.MemberType), "Organisationen sind als Mitglieder nicht zugelassen.");
        }
    }

    /// <summary>Validiert individuelle Feldwerte gegen die aktiven Definitionen der Organisation.</summary>
    private async Task ValidateCustomFieldValuesAsync(
        Guid organizationId,
        IReadOnlyDictionary<Guid, string?> values,
        CancellationToken cancellationToken)
    {
        var definitions = await dbContext.CustomFieldDefinitions.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                           item.EntityType == "Member" && !item.IsDeleted)
            .ToListAsync(cancellationToken);
        var allowedIds = definitions.Select(item => item.CustomFieldId).ToHashSet();
        foreach (var fieldId in values.Keys.Where(fieldId => !allowedIds.Contains(fieldId)))
        {
            ModelState.AddModelError(nameof(MemberProfileRequest.CustomFieldValues), $"Custom field {fieldId} is not available.");
        }

        foreach (var definition in definitions)
        {
            values.TryGetValue(definition.CustomFieldId, out var value);
            if (definition.IsRequired && string.IsNullOrWhiteSpace(value))
            {
                ModelState.AddModelError(
                    nameof(MemberProfileRequest.CustomFieldValues),
                    $"{definition.Label} is required.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(value)) continue;
            var valid = definition.FieldType switch
            {
                "Number" => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _),
                "Date" => DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                "Boolean" => bool.TryParse(value, out _),
                _ => definition.Label.Equals("Alte Mitgliedsnummer", StringComparison.OrdinalIgnoreCase) || value.Length <= 4000
            };
            if (!valid)
            {
                ModelState.AddModelError(
                    nameof(MemberProfileRequest.CustomFieldValues),
                    $"{definition.Label} has an invalid value.");
            }
        }
    }

    /// <summary>Erstellt aus dem bestehenden Profil und den übermittelten Feldern einen vollständigen Validierungsstand.</summary>
    private static MemberProfileRequest MergeRequest(Member member, MemberProfileRequest request) =>
        new()
        {
            MemberType = request.MemberType ?? member.MemberType,
            FirstName = request.FirstName ?? member.FirstName,
            LastName = request.LastName ?? member.LastName,
            CompanyName = request.CompanyName ?? member.CompanyName,
            BirthDate = (request.MemberType ?? member.MemberType) == "Person"
                ? request.BirthDate ?? member.BirthDate
                : null,
            Gender = (request.MemberType ?? member.MemberType) == "Person"
                ? request.Gender ?? member.Gender
                : null,
            Address = request.Address ?? (member.Address is null
                ? null
                : new MemberAddressRequest
                {
                    Street = member.Address.Street,
                    City = member.Address.City,
                    PostalCode = member.Address.PostalCode
                }),
            PrimaryEmail = request.PrimaryEmail ?? member.PrimaryEmail,
            Phone = request.Phone ?? member.Phone,
            Mobile = request.Mobile ?? member.Mobile,
            EntryDate = request.EntryDate ?? member.EntryDate,
            ExitDate = request.ExitDate ?? member.ExitDate,
            Status = request.Status ?? member.Status,
            Memberships = request.Memberships,
            HasNoBankAccount = request.HasNoBankAccount ?? member.HasNoBankAccount,
            EmailConsentStatus = request.EmailConsentStatus ?? member.EmailConsentStatus,
            AutomatedEmailsEnabled = request.AutomatedEmailsEnabled ?? member.AutomatedEmailsEnabled,
            CustomFieldValues = request.CustomFieldValues
        };

    /// <summary>Ermittelt das wirksame Eintrittsdatum aus Profilfeld oder frühester Mitgliedschaft.</summary>
    private static DateOnly? ResolveEntryDate(Member member, IReadOnlyList<Membership>? pendingMemberships)
    {
        var all = pendingMemberships is null ? member.Memberships : [.. member.Memberships, .. pendingMemberships];
        return member.EntryDate ?? all
            .OrderBy(membership => membership.StartDate)
            .Select(membership => (DateOnly?)membership.StartDate)
            .FirstOrDefault();
    }

    /// <summary>Ermittelt das wirksame Austrittsdatum aus Profilfeld oder vollständig beendeten Mitgliedschaften.</summary>
    private static DateOnly? ResolveExitDate(Member member, IReadOnlyList<Membership>? pendingMemberships)
    {
        if (member.ExitDate is { } exitDate)
        {
            return exitDate;
        }

        var all = pendingMemberships is null ? [.. member.Memberships] : member.Memberships.Concat(pendingMemberships).ToArray();
        var endedMemberships = all.Where(membership => membership.EndDate is not null).ToArray();
        return endedMemberships.Length == 0 || endedMemberships.Length < all.Length
            ? null
            : endedMemberships.Max(membership => membership.EndDate);
    }

    /// <summary>Erfasst eine nachvollziehbare Profiländerung mit Akteur und UTC-Zeitpunkt.</summary>
    private void AddAuditEntry(
        Guid organizationId,
        Guid administratorId,
        Guid memberId,
        string action,
        string changeSummary)
    {
        dbContext.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            Action = action,
            EntityType = "Member",
            EntityId = memberId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = changeSummary
        });
    }

    /// <summary>Erzeugt einen organisationsgebundenen Mitgliedschaftsdatensatz aus einer validierten Anfrage.</summary>
    private static Membership ToMembership(
        Guid organizationId,
        Guid memberId,
        MembershipRequest request) =>
        new()
        {
            MembershipId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            StartDate = request.StartDate!.Value,
            EndDate = request.EndDate,
            Status = request.Status.Trim(),
            GroupIds = JsonSerializer.Serialize(request.GroupIds ?? []),
            FeePlanId = request.FeePlanId
        };

    /// <summary>Wandelt optionale Leerwerte in null um und entfernt äußere Leerzeichen.</summary>
    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Normalisiert die Pflichtfelder einer validierten Adresse vor dem Speichern.</summary>
    private static MemberAddress? NormalizeAddress(MemberAddressRequest? address) =>
        address is null
            ? null
            : new MemberAddress
            {
                Street = address.Street!.Trim(),
                City = address.City!.Trim(),
                PostalCode = address.PostalCode!.Trim()
            };

    /// <summary>Leitet Profilstatus und Austrittsdatum aus den gespeicherten Mitgliedschaften ab.</summary>
    private static void SynchronizeMemberStatus(Member member)
    {
        if (member.Memberships.Any(membership =>
                string.Equals(membership.Status, "Active", StringComparison.OrdinalIgnoreCase)))
        {
            member.Status = "Active";
            member.ExitDate = null;
            return;
        }

        var latestMembership = member.Memberships
            .OrderByDescending(membership => membership.StartDate)
            .FirstOrDefault();
        if (latestMembership is null)
        {
            return;
        }

        member.Status = string.Equals(latestMembership.Status, "Ended", StringComparison.OrdinalIgnoreCase) ||
                        latestMembership.EndDate is not null
            ? "Former"
            : latestMembership.Status;
        member.ExitDate = member.Status == "Former" ? latestMembership.EndDate : null;
    }

    /// <summary>Fügt ein Feld nur dann zur Audit-Zusammenfassung hinzu, wenn sich sein Wert geändert hat.</summary>
    private static void AddChangedField<T>(
        ICollection<string> changedFields,
        string fieldName,
        T currentValue,
        T updatedValue)
    {
        if (!EqualityComparer<T>.Default.Equals(currentValue, updatedValue))
        {
            changedFields.Add(fieldName);
        }
    }

    /// <summary>Überführt ein Mitglied und seine Historie in den stabilen API-Antwortvertrag.</summary>
    private async Task<MemberProfileResponse> ToResponseAsync(Member member, CancellationToken cancellationToken)
    {
        var oldFields = await dbContext.CustomFieldDefinitions.AsNoTracking().Where(field =>
            field.OrganizationId == member.OrganizationId && field.EntityType == "Member" && !field.IsDeleted &&
            field.FieldType == "Text" && field.Label.ToLower() == "alte mitgliedsnummer").ToListAsync(cancellationToken);
        var oldFieldId = oldFields.Count == 1 ? oldFields[0].CustomFieldId : (Guid?)null;
        var oldNumberConflict = await dbContext.DataQualityIssues.AsNoTracking().AnyAsync(item =>
            item.OrganizationId == member.OrganizationId && item.EntityType == "Member" && item.EntityId == member.MemberId &&
            item.Code == "DfbNetOldNumberConflict" && !item.IsResolved, cancellationToken);
        var paidForCandidates = await dbContext.ContributionPayerAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId && item.PayerMemberId == member.MemberId)
            .Join(dbContext.Members.AsNoTracking().Where(item =>
                    item.OrganizationId == member.OrganizationId && !item.IsDeleted),
                assignment => new { assignment.OrganizationId, MemberId = assignment.MemberId },
                item => new { item.OrganizationId, item.MemberId },
                (assignment, item) => new { item.MemberId, item.MemberType, item.FirstName, item.LastName, item.CompanyName })
            .ToListAsync(cancellationToken);
        var paidForMembers = paidForCandidates
            .Select(item => new MemberPaidForResponse(item.MemberId,
                MemberDisplayName(item.MemberType, item.FirstName, item.LastName, item.CompanyName)))
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var payerAssignment = await dbContext.ContributionPayerAssignments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == member.OrganizationId && item.MemberId == member.MemberId, cancellationToken);
        var payerMemberId = payerAssignment?.PayerMemberId;
        var externalPayerId = payerAssignment?.ExternalPayerId;
        string? payerMemberName = null;
        string? externalPayerName = null;
        if (payerMemberId is { } payerId)
        {
            var payer = await dbContext.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == member.OrganizationId && item.MemberId == payerId, cancellationToken);
            if (payer is not null)
                payerMemberName = MemberDisplayName(payer.MemberType, payer.FirstName, payer.LastName, payer.CompanyName);
        }
        else if (externalPayerId is { } externalId)
        {
            externalPayerName = await dbContext.ExternalPayers.AsNoTracking()
                .Where(item => item.OrganizationId == member.OrganizationId && item.ExternalPayerId == externalId)
                .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);
        }
        var paysForOthers = member.PaysForOthers || paidForMembers.Length > 0;
        var mainGroupId = await dbContext.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId && item.IsMainGroup)
            .Select(item => item.GroupId).SingleOrDefaultAsync(cancellationToken);
        var assignmentGroups = await dbContext.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId && item.MemberId == member.MemberId &&
                           item.GroupId != mainGroupId)
            .Select(item => new { item.GroupAssignmentId, item.GroupId, item.ValidFrom, item.ValidUntil }).ToListAsync(cancellationToken);
        var timedAssignments = assignmentGroups.Where(item => item.ValidFrom != null).ToList();
        var mainAssignment = await dbContext.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId && item.MemberId == member.MemberId &&
                           item.GroupId == mainGroupId)
            .Select(item => new { item.GroupAssignmentId, item.ValidFrom, item.ValidUntil }).SingleOrDefaultAsync(cancellationToken);
        var contributionAssignments = await dbContext.ContributionGroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId && item.MemberId == member.MemberId &&
                           item.GroupId != null)
            .ToListAsync(cancellationToken);
        var contributionGroupIds = contributionAssignments.Select(item => item.ContributionGroupId).Distinct().ToArray();
        var contributionGroupNames = contributionGroupIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await dbContext.ContributionGroups.AsNoTracking()
                .Where(item => item.OrganizationId == member.OrganizationId &&
                               contributionGroupIds.Contains(item.ContributionGroupId))
                .ToDictionaryAsync(item => item.ContributionGroupId, item => item.Name, cancellationToken);
        ContributionGroupAssignment? CurrentContribution(Guid? groupId) =>
            groupId is null ? null : contributionAssignments
                .Where(item => item.GroupId == groupId)
                .OrderByDescending(item => item.ValidFrom)
                .FirstOrDefault();
        string? ContributionName(ContributionGroupAssignment? assignment) =>
            assignment is not null && contributionGroupNames.TryGetValue(
                assignment.ContributionGroupId, out var contributionName) ? contributionName : null;
        var mainContribution = CurrentContribution(mainGroupId);
        var mainMembership = mainAssignment is null
            ? null
            : new MainMembershipResponse(
                mainAssignment.ValidFrom,
                mainAssignment.ValidUntil,
                mainGroupId,
                mainAssignment.GroupAssignmentId,
                mainContribution?.ContributionGroupId,
                ContributionName(mainContribution));
        var groupIds = (JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? []).Where(id => id != mainGroupId).ToArray();
        var allGroupIds = groupIds.Concat(assignmentGroups.Select(item => item.GroupId)).Distinct().ToArray();
        var groupRows = await dbContext.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId && !item.IsDeleted && allGroupIds.Contains(item.GroupId))
            .Select(item => new { item.GroupId, item.Name }).ToListAsync(cancellationToken);
        var memberGroups = groupRows.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(item =>
            {
                var assignment = assignmentGroups.FirstOrDefault(entry => entry.GroupId == item.GroupId);
                var contribution = CurrentContribution(item.GroupId);
                return new MemberGroupResponse(
                    item.GroupId, item.Name, assignment?.ValidFrom, assignment?.ValidUntil,
                    assignment?.GroupAssignmentId, contribution?.ContributionGroupId, ContributionName(contribution));
            }).ToArray();
        var includePaymentHistory = TryGetScope(out var permissionOrganizationId, out var permissionAdministratorId) &&
            (await EffectivePermissions.GetAsync(dbContext, permissionOrganizationId, permissionAdministratorId,
                cancellationToken)).Contains("finance.read");
        var includeCoursePayments = includePaymentHistory &&
            (await EffectivePermissions.GetAsync(dbContext, permissionOrganizationId, permissionAdministratorId,
                cancellationToken)).Contains("courses.read");
        var paymentHistory = includePaymentHistory
            ? await BuildPaymentHistoryAsync(member, includeCoursePayments, cancellationToken)
            : new MemberPaymentHistoryResponse([], []);
        var honorRows = await (from assignment in dbContext.MemberHonors.AsNoTracking()
            join honor in dbContext.Honors.AsNoTracking()
                on new { assignment.OrganizationId, assignment.HonorId } equals new { honor.OrganizationId, honor.HonorId }
            where assignment.OrganizationId == member.OrganizationId && assignment.MemberId == member.MemberId
            select new { honor.HonorId, honor.Name, honor.Description, honor.FeeExemptionScope, honor.IsActive, assignment.AwardedAt, assignment.Comment })
            .ToListAsync(cancellationToken);
        var honors = honorRows
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.HonorId)
            .Select(item => new MemberHonorResponse(
                item.HonorId, item.Name, item.Description, item.FeeExemptionScope, item.IsActive, item.AwardedAt, item.Comment))
            .ToArray();
        if (timedAssignments.Count == 0) return ToResponse(member, groupIds, oldFieldId, oldNumberConflict,
            paysForOthers, paidForMembers, payerMemberId, payerMemberName, externalPayerId, externalPayerName,
            mainMembership, honors, memberGroups, paymentHistory);
        var zone = await dbContext.Organizations.AsNoTracking().Where(item => item.OrganizationId == member.OrganizationId)
            .Select(item => item.TimeZone).SingleAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        var activeGroups = timedAssignments.Where(item => item.ValidFrom <= today && (item.ValidUntil is null || item.ValidUntil >= today))
            .Select(item => item.GroupId);
        return ToResponse(member, groupIds.Union(activeGroups).ToArray(), oldFieldId, oldNumberConflict,
            paysForOthers, paidForMembers, payerMemberId, payerMemberName, externalPayerId, externalPayerName,
            mainMembership, honors, memberGroups, paymentHistory);
    }

    /// <summary>Liest die Beitragsforderungen sowie SEPA-Abbuchungen und Stornierungen aus Beiträgen und Kursen eines Mitglieds.</summary>
    private async Task<MemberPaymentHistoryResponse> BuildPaymentHistoryAsync(
        Member member, bool includeCoursePayments, CancellationToken cancellationToken)
    {
        var claims = await dbContext.ContributionClaims.AsNoTracking().Where(item =>
                item.OrganizationId == member.OrganizationId && item.MemberId == member.MemberId)
            .ToListAsync(cancellationToken);
        var claimResponses = new List<MemberContributionClaimResponse>();
        var payments = new List<MemberContributionPaymentResponse>();
        if (claims.Count > 0)
        {
            var groupIds = claims.Where(item => item.GroupId is not null)
                .Select(item => item.GroupId!.Value).Distinct().ToArray();
            var groupNames = groupIds.Length == 0
                ? new Dictionary<Guid, string>()
                : await dbContext.Groups.AsNoTracking().Where(item =>
                        item.OrganizationId == member.OrganizationId && groupIds.Contains(item.GroupId))
                    .ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
            var contributionGroupIds = claims.Select(item => item.ContributionGroupId).Distinct().ToArray();
            var contributionGroupNames = await dbContext.ContributionGroups.AsNoTracking().Where(item =>
                    item.OrganizationId == member.OrganizationId &&
                    contributionGroupIds.Contains(item.ContributionGroupId))
                .ToDictionaryAsync(item => item.ContributionGroupId, item => item.Name, cancellationToken);
            var claimIds = claims.Select(item => item.ContributionClaimId).ToArray();
            var events = await dbContext.ContributionClaimEvents.AsNoTracking().Where(item =>
                    item.OrganizationId == member.OrganizationId && claimIds.Contains(item.ContributionClaimId))
                .OrderBy(item => item.OccurredAt).ToListAsync(cancellationToken);
            var claimMap = claims.ToDictionary(item => item.ContributionClaimId);
            string? GroupName(Guid? groupId) =>
                groupId is not null && groupNames.TryGetValue(groupId.Value, out var name) ? name : null;
            string ContributionGroupName(Guid id) =>
                contributionGroupNames.TryGetValue(id, out var name) ? name : "Unbekannte Beitragsgruppe";
            payments.AddRange(events.Select(item =>
            {
                var claim = claimMap[item.ContributionClaimId];
                return new MemberContributionPaymentResponse(
                    item.ContributionClaimEventId, item.ContributionClaimId, item.Kind,
                    GroupName(claim.GroupId), claim.ContributionYear, ContributionGroupName(claim.ContributionGroupId),
                    item.Amount, item.Currency, item.OccurredAt, item.Reason);
            }));
            foreach (var claim in claims)
            {
                if (claim.Status == "Paid" && claim.PaidAt is { } paidAt &&
                    !events.Any(item => item.ContributionClaimId == claim.ContributionClaimId && item.Kind == "Charge"))
                {
                    payments.Add(new MemberContributionPaymentResponse(
                        Guid.NewGuid(), claim.ContributionClaimId, "Charge",
                        GroupName(claim.GroupId), claim.ContributionYear, ContributionGroupName(claim.ContributionGroupId),
                        claim.Amount, claim.Currency, paidAt, null));
                }
                if (claim.ReturnedAt is { } returnedAt &&
                    !events.Any(item => item.ContributionClaimId == claim.ContributionClaimId && item.Kind == "Return"))
                {
                    payments.Add(new MemberContributionPaymentResponse(
                        Guid.NewGuid(), claim.ContributionClaimId, "Return",
                        GroupName(claim.GroupId), claim.ContributionYear, ContributionGroupName(claim.ContributionGroupId),
                        claim.Amount, claim.Currency, returnedAt, claim.FailureReason));
                }
            }
            claimResponses.AddRange(claims.OrderByDescending(item => item.ContributionYear)
                .ThenBy(item => ContributionGroupName(item.ContributionGroupId), StringComparer.CurrentCultureIgnoreCase)
                .Select(item => new MemberContributionClaimResponse(
                    item.ContributionClaimId, item.GroupId, GroupName(item.GroupId), item.ContributionYear,
                    ContributionGroupName(item.ContributionGroupId), item.Amount, item.Currency, item.Status,
                    item.PaidAt, item.ReturnedAt, item.FailureReason)));
        }
        if (includeCoursePayments)
        {
            var courseEvents = await (from paymentEvent in dbContext.CoursePaymentEvents.AsNoTracking()
                join enrollment in dbContext.CourseEnrollments.AsNoTracking()
                    on paymentEvent.CourseEnrollmentId equals enrollment.CourseEnrollmentId
                join course in dbContext.Courses.AsNoTracking() on enrollment.CourseId equals course.CourseId
                where paymentEvent.OrganizationId == member.OrganizationId &&
                      enrollment.OrganizationId == member.OrganizationId && course.OrganizationId == member.OrganizationId &&
                      enrollment.MemberId == member.MemberId
                orderby paymentEvent.OccurredAt
                select new { paymentEvent, course.Title }).ToListAsync(cancellationToken);
            payments.AddRange(courseEvents.Select(item => new MemberContributionPaymentResponse(
                item.paymentEvent.CoursePaymentEventId, Guid.Empty, item.paymentEvent.Kind, "Kurs",
                item.paymentEvent.OccurredAt.Year, item.Title, item.paymentEvent.Amount, item.paymentEvent.Currency,
                item.paymentEvent.OccurredAt, item.paymentEvent.Reason, "Course")));
        }
        return new MemberPaymentHistoryResponse(
            claimResponses.ToArray(),
            payments.OrderByDescending(item => item.OccurredAt).ToArray());
    }

    /// <summary>Bildet den Anzeigenamen eines Mitglieds aus Firmen- oder Personendaten.</summary>
    private static string MemberDisplayName(string? memberType, string? firstName, string? lastName, string? companyName) =>
        memberType == "Company"
            ? companyName ?? "Organisation"
            : string.Join(" ", new[] { firstName, lastName }.Where(value => !string.IsNullOrWhiteSpace(value)));

    /// <summary>Überführt ein Mitglied und seine Historie in den stabilen API-Antwortvertrag.</summary>
    private static MemberProfileResponse ToResponse(Member member, IReadOnlyList<Guid> groupIds, Guid? oldFieldId,
        bool oldNumberConflict, bool paysForOthers, IReadOnlyList<MemberPaidForResponse> paidForMembers,
        Guid? payerMemberId, string? payerMemberName, Guid? externalPayerId, string? externalPayerName,
        MainMembershipResponse? mainMembership, IReadOnlyList<MemberHonorResponse> honors,
        IReadOnlyList<MemberGroupResponse>? groups = null,
        MemberPaymentHistoryResponse? paymentHistory = null) =>
        new(
            member.MemberId,
            member.MemberType,
            member.FirstName,
            member.LastName,
            member.CompanyName,
            member.BirthDate,
            member.Address is null
                ? null
                : new MemberAddressResponse(
                    member.Address.Street,
                    member.Address.City,
                    member.Address.PostalCode),
            member.PrimaryEmail,
            member.EntryDate,
            member.ExitDate,
            member.Status,
            member.Memberships
                .OrderBy(item => item.StartDate)
                .Select(item => new MembershipResponse(
                    item.MembershipId,
                    item.StartDate,
                    item.EndDate,
                    item.Status,
                    JsonSerializer.Deserialize<Guid[]>(item.GroupIds) ?? [],
                    item.FeePlanId))
                .ToArray(),
            groupIds,
            JsonSerializer.Deserialize<Dictionary<Guid, string?>>(member.CustomFieldValues) ?? [],
            member.Phone,
            member.Mobile,
            honors,
            member.MemberNumber,
            oldFieldId,
            oldNumberConflict,
            paysForOthers,
            paidForMembers,
            payerMemberId,
            payerMemberName,
            externalPayerId,
            externalPayerName,
            mainMembership)
        {
            Groups = groups ?? [],
            PaymentHistory = paymentHistory ?? new MemberPaymentHistoryResponse([], []),
            Gender = member.Gender,
            HasNoBankAccount = member.HasNoBankAccount,
            EmailConsentStatus = member.EmailConsentStatus,
            AutomatedEmailsEnabled = member.AutomatedEmailsEnabled
        };
}
