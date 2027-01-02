using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Implementiert Profilpflege, Anträge, Portal-Einstellungen und Mandate für Mitglieder.</summary>
public sealed class MemberPortalService(WeVereinDbContext db) : IMemberPortalService
{
    /// <summary>Die Felder, die grundsätzlich für die Bearbeitung im Mitgliederbereich freigegeben werden können.</summary>
    public static readonly string[] SupportedProfileFields =
        ["firstName", "lastName", "companyName", "birthDate", "phone", "mobile", "address"];

    private static readonly string[] RequestTypes = ["DataChange", "Cancellation", "ExpenseReimbursement"];
    private static readonly string[] DefaultVisibleFields = ["phone", "mobile", "address"];

    /// <summary>Liefert das eigene freigegebene Profil und die zulässigen Bearbeitungsfelder.</summary>
    public async Task<MemberPortalProfileResponse> GetProfileAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        var preference = await EnsurePreferenceAsync(account.OrganizationId, account.MemberId, cancellationToken);
        return await ToProfileResponseAsync(member, preference, cancellationToken);
    }

    /// <summary>Ändert ausschließlich freigegebene eigene Profilfelder des Mitglieds.</summary>
    public async Task<MemberPortalProfileResponse> UpdateProfileAsync(
        Guid memberAccountId, MemberPortalProfileUpdateRequest request, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        var preference = await EnsurePreferenceAsync(account.OrganizationId, account.MemberId, cancellationToken);
        ValidateProfileUpdate(member, preference, request);
        ApplyProfileUpdate(member, request);
        await db.SaveChangesAsync(cancellationToken);
        return await ToProfileResponseAsync(member, preference, cancellationToken);
    }

    /// <summary>Liefert die persönlichen Portal-Einstellungen des Mitglieds.</summary>
    public async Task<PortalPreferenceResponse> GetPreferencesAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var preference = await EnsurePreferenceAsync(account.OrganizationId, account.MemberId, cancellationToken);
        return ToPreferenceResponse(preference);
    }

    /// <summary>Speichert die Benachrichtigungseinstellungen des Mitglieds.</summary>
    public async Task<PortalPreferenceResponse> UpdateNotificationSettingsAsync(
        Guid memberAccountId, PortalPreferenceUpdateRequest request, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var preference = await EnsurePreferenceAsync(account.OrganizationId, account.MemberId, cancellationToken);
        if (request.NotificationSettings is not null)
        {
            var merged = ReadNotificationSettings(preference);
            foreach (var entry in request.NotificationSettings) merged[entry.Key] = entry.Value;
            preference.NotificationSettings = JsonSerializer.Serialize(merged);
            preference.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        return ToPreferenceResponse(preference);
    }

    /// <summary>Liefert die Portal-Einstellungen eines Mitglieds für die Administration.</summary>
    public async Task<PortalPreferenceResponse?> GetMemberPreferencesAsync(
        Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        if (!await db.Members.AsNoTracking().AnyAsync(member =>
                member.OrganizationId == organizationId && member.MemberId == memberId && !member.IsDeleted,
                cancellationToken)) return null;
        var preference = await db.PortalPreferences.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        return preference is null
            ? new PortalPreferenceResponse(DefaultVisibleFields, new Dictionary<string, bool> { ["email"] = true })
            : ToPreferenceResponse(preference);
    }

    /// <summary>Ändert die freigegebenen Profilfelder und Benachrichtigungseinstellungen eines Mitglieds.</summary>
    public async Task<PortalPreferenceResponse?> UpdateMemberPreferencesAsync(
        Guid organizationId, Guid memberId, PortalPreferenceUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Members.AsNoTracking().AnyAsync(member =>
                member.OrganizationId == organizationId && member.MemberId == memberId && !member.IsDeleted,
                cancellationToken)) return null;
        string[]? fields = null;
        if (request.VisibleProfileFields is not null)
        {
            if (request.VisibleProfileFields.Distinct(StringComparer.Ordinal).Count() != request.VisibleProfileFields.Count ||
                request.VisibleProfileFields.Any(field => !SupportedProfileFields.Contains(field, StringComparer.Ordinal)))
                throw new ArgumentException("VisibleProfileFields enthält nicht unterstützte oder doppelte Felder.");
            fields = request.VisibleProfileFields.ToArray();
        }
        var preference = await EnsurePreferenceAsync(organizationId, memberId, cancellationToken);
        if (fields is not null) preference.VisibleProfileFields = JsonSerializer.Serialize(fields);
        if (request.NotificationSettings is not null)
        {
            if (request.NotificationSettings.Keys.Any(key => key != "email"))
                throw new ArgumentException("Die persönlichen Benachrichtigungskanäle kann nur das Mitglied ändern.");
            var merged = ReadNotificationSettings(preference);
            foreach (var entry in request.NotificationSettings) merged[entry.Key] = entry.Value;
            preference.NotificationSettings = JsonSerializer.Serialize(merged);
        }
        preference.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return ToPreferenceResponse(preference);
    }

    /// <summary>Listet die eigenen Anträge des angemeldeten Mitglieds.</summary>
    public async Task<IReadOnlyList<MemberRequestResponse>> ListOwnRequestsAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        var rows = await db.MemberRequests.AsNoTracking().Where(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId == account.MemberId)
            .OrderByDescending(item => item.SubmittedAt).ThenBy(item => item.MemberRequestId)
            .ToListAsync(cancellationToken);
        var reviewers = await ReviewerNamesAsync(account.OrganizationId, rows, cancellationToken);
        var attachments = await AttachmentMapAsync(account.OrganizationId, rows.Select(item => item.MemberRequestId), cancellationToken);
        return rows.Select(item => ToRequestResponse(item, DisplayName(member), reviewers,
            attachments.GetValueOrDefault(item.MemberRequestId))).ToArray();
    }

    /// <summary>Legt einen neuen offenen Selbstbedienungsantrag des Mitglieds an.</summary>
    public async Task<MemberRequestResponse> CreateRequestAsync(
        Guid memberAccountId, CreateMemberRequestRequest request, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        var requestType = request.RequestType?.Trim() ?? "";
        if (!RequestTypes.Contains(requestType, StringComparer.Ordinal))
            throw new ArgumentException("RequestType must be DataChange, Cancellation, or ExpenseReimbursement.");
        if (requestType == "ExpenseReimbursement")
            throw new ArgumentException("Ein Antrag auf Auslagenersatz muss mit Beschreibung, Betrag und Belegen eingereicht werden.");
        var payload = NormalizePayload(request.Payload);
        if (requestType == "DataChange" && payload.Count == 0)
            throw new ArgumentException("Für eine Datenänderung sind Antragsdaten erforderlich.");
        var serialized = JsonSerializer.Serialize(payload);
        if (serialized.Length > 10000)
            throw new ArgumentException("Die Antragsdaten sind zu umfangreich.");
        var item = new MemberRequest
        {
            MemberRequestId = Guid.NewGuid(),
            OrganizationId = account.OrganizationId,
            MemberId = account.MemberId,
            RequestType = requestType,
            Payload = serialized,
            SubmittedAt = DateTimeOffset.UtcNow,
            Status = "Open"
        };
        db.MemberRequests.Add(item);
        await AddSubmissionAuditAsync(account.OrganizationId, item, null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return ToRequestResponse(item, DisplayName(member), []);
    }

    /// <summary>Legt einen Auslagenersatz-Antrag mit Pflichtbeschreibung, Pflichtbetrag und Belegen atomar an.</summary>
    public async Task<MemberRequestResponse> CreateExpenseRequestAsync(
        Guid memberAccountId, CreateExpenseReimbursementRequest request, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        var requestType = request.RequestType?.Trim() ?? "";
        if (requestType != "ExpenseReimbursement")
            throw new ArgumentException("Dieser Endpunkt akzeptiert ausschließlich Auslagenersatz-Anträge.");
        var note = Normalize(request.Note);
        if (note is null)
            throw new ArgumentException("Die Beschreibung ist erforderlich.");
        if (note.Length > MemberRequestAttachmentValidator.MaximumNoteLength)
            throw new ArgumentException("Die Beschreibung darf höchstens 1000 Zeichen lang sein.");
        var amount = ParseAmount(request.Amount);
        var uploads = request.Attachments ?? [];
        if (uploads.Count == 0)
            throw new ArgumentException("Für einen Auslagenersatz-Antrag ist mindestens ein Beleg erforderlich.");
        if (uploads.Count > MemberRequestAttachmentValidator.MaximumAttachmentCount)
            throw new ArgumentException("Für einen Antrag sind höchstens fünf Belege zulässig.");
        var prepared = new List<(string FileName, string MimeType, byte[] Content)>();
        foreach (var upload in uploads)
        {
            var content = upload.Content ?? [];
            if (content.Length == 0)
                throw new ArgumentException("Die Belegdatei ist leer.");
            if (!MemberRequestAttachmentValidator.TryValidate(content, out var contentType, out var error, out _))
                throw new ArgumentException(error ?? "Die Belegdatei ist ungültig.");
            var fileName = MemberRequestAttachmentValidator.SanitizeFileName(upload.FileName, contentType!);
            prepared.Add((fileName, contentType!, content));
        }
        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["note"] = note,
            ["amount"] = amount.ToString("0.00", CultureInfo.InvariantCulture)
        };
        var now = DateTimeOffset.UtcNow;
        var item = new MemberRequest
        {
            MemberRequestId = Guid.NewGuid(),
            OrganizationId = account.OrganizationId,
            MemberId = account.MemberId,
            RequestType = requestType,
            Payload = JsonSerializer.Serialize(payload),
            SubmittedAt = now,
            Status = "Open"
        };
        var attachments = prepared.Select(file => new MemberRequestAttachment
        {
            MemberRequestAttachmentId = Guid.NewGuid(),
            OrganizationId = account.OrganizationId,
            MemberRequestId = item.MemberRequestId,
            FileName = file.FileName,
            MimeType = file.MimeType,
            SizeBytes = file.Content.LongLength,
            Content = file.Content,
            CreatedAt = now
        }).ToList();
        db.MemberRequests.Add(item);
        db.MemberRequestAttachments.AddRange(attachments);
        await AddSubmissionAuditAsync(account.OrganizationId, item, attachments, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        var metadata = attachments.OrderBy(item => item.CreatedAt).ThenBy(item => item.MemberRequestAttachmentId)
            .Select(item => new MemberRequestAttachmentResponse(item.MemberRequestAttachmentId, item.FileName,
                item.MimeType, item.SizeBytes)).ToArray();
        return ToRequestResponse(item, DisplayName(member), [], metadata);
    }

    /// <summary>Liefert einen Beleg eines eigenen Antrags nur für das angemeldete Mitglied derselben Organisation.</summary>
    public async Task<MemberRequestAttachmentContent?> GetOwnRequestAttachmentAsync(
        Guid memberAccountId, Guid requestId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
            item.MemberAccountId == memberAccountId, cancellationToken);
        if (account is null) return null;
        var memberActive = await db.Members.AsNoTracking().AnyAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId == account.MemberId && !item.IsDeleted,
            cancellationToken);
        if (!memberActive) return null;
        var owned = await db.MemberRequests.AsNoTracking().AnyAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MemberRequestId == requestId &&
            item.MemberId == account.MemberId, cancellationToken);
        if (!owned) return null;
        return await db.MemberRequestAttachments.AsNoTracking()
            .Where(item => item.OrganizationId == account.OrganizationId &&
                item.MemberRequestAttachmentId == attachmentId && item.MemberRequestId == requestId)
            .Select(item => new MemberRequestAttachmentContent(item.FileName, item.MimeType, item.Content))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Liefert einen Beleg eines Antrags der eigenen Organisation für die Administration.</summary>
    public async Task<MemberRequestAttachmentContent?> GetRequestAttachmentAsync(
        Guid organizationId, Guid requestId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var exists = await db.MemberRequests.AsNoTracking().AnyAsync(item =>
            item.OrganizationId == organizationId && item.MemberRequestId == requestId, cancellationToken);
        if (!exists) return null;
        return await db.MemberRequestAttachments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                item.MemberRequestAttachmentId == attachmentId && item.MemberRequestId == requestId)
            .Select(item => new MemberRequestAttachmentContent(item.FileName, item.MimeType, item.Content))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Listet Anträge der Organisation optional nach Status und Mitglied gefiltert.</summary>
    public async Task<IReadOnlyList<MemberRequestResponse>> ListRequestsAsync(
        Guid organizationId, string? status, Guid? memberId, CancellationToken cancellationToken)
    {
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        if (normalizedStatus is not null and not ("Open" or "Approved" or "Rejected"))
            throw new ArgumentException("Status must be Open, Approved, or Rejected.");
        var query = db.MemberRequests.AsNoTracking().Where(item => item.OrganizationId == organizationId);
        if (normalizedStatus is not null) query = query.Where(item => item.Status == normalizedStatus);
        if (memberId is { } selectedMember) query = query.Where(item => item.MemberId == selectedMember);
        var rows = await query.OrderByDescending(item => item.SubmittedAt).ThenBy(item => item.MemberRequestId)
            .ToListAsync(cancellationToken);
        var memberIds = rows.Select(item => item.MemberId).Distinct().ToArray();
        var members = await db.Members.AsNoTracking()
            .Where(member => member.OrganizationId == organizationId && memberIds.Contains(member.MemberId))
            .ToListAsync(cancellationToken);
        var memberMap = members.ToDictionary(member => member.MemberId, DisplayName);
        var reviewers = await ReviewerNamesAsync(organizationId, rows, cancellationToken);
        var attachments = await AttachmentMapAsync(organizationId, rows.Select(item => item.MemberRequestId), cancellationToken);
        return rows.Select(item => ToRequestResponse(item,
            memberMap.GetValueOrDefault(item.MemberId, "Mitglied"), reviewers,
            attachments.GetValueOrDefault(item.MemberRequestId))).ToArray();
    }

    /// <summary>Entscheidet über einen offenen Antrag und wendet genehmigte Datenänderungen an.</summary>
    public async Task<MemberRequestResponse?> DecideRequestAsync(
        Guid organizationId, Guid actorId, Guid requestId, MemberRequestDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var decision = request.Decision?.Trim() ?? "";
        if (decision is not ("Approved" or "Rejected"))
            throw new ArgumentException("Decision must be Approved or Rejected.");
        var note = Normalize(request.Note);
        if (note?.Length > 1000) throw new ArgumentException("Note cannot exceed 1000 characters.");
        var item = await db.MemberRequests.SingleOrDefaultAsync(requestItem =>
            requestItem.OrganizationId == organizationId && requestItem.MemberRequestId == requestId, cancellationToken);
        if (item is null) return null;
        if (item.Status != "Open")
            throw new InvalidOperationException("Über diesen Antrag wurde bereits entschieden.");
        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(entry =>
            entry.OrganizationId == organizationId && entry.MemberId == item.MemberId && !entry.IsDeleted, cancellationToken);
        if (member is null) throw new ArgumentException("Das zum Antrag gehörende Mitglied ist nicht mehr verfügbar.");
        if (decision == "Approved" && item.RequestType == "DataChange")
        {
            var trackedMember = await db.Members.SingleAsync(entry =>
                entry.OrganizationId == organizationId && entry.MemberId == item.MemberId, cancellationToken);
            ApplyRequestDataChange(trackedMember, ReadPayload(item.Payload));
        }
        item.Status = decision;
        item.ReviewedBy = actorId;
        item.ReviewedAt = DateTimeOffset.UtcNow;
        item.DecisionNote = note;
        var decidedAt = DateTimeOffset.UtcNow;
        var localToday = await OrganizationClock.GetLocalTodayAsync(db, organizationId, cancellationToken);
        var retainUntil = new DateOnly(localToday.Year + 10, 12, 31);
        var pendingAttachments = await db.MemberRequestAttachments.Where(attachment =>
            attachment.OrganizationId == organizationId && attachment.MemberRequestId == item.MemberRequestId &&
            attachment.RetainUntil == null).ToListAsync(cancellationToken);
        foreach (var attachment in pendingAttachments) attachment.RetainUntil = retainUntil;
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            EntityType = "MemberRequest",
            EntityId = item.MemberRequestId,
            Action = "MemberRequestReviewed",
            OccurredAt = decidedAt,
            ChangeSummary = decision == "Approved" ? "Mitgliedsantrag genehmigt." : "Mitgliedsantrag abgelehnt."
        });
        await db.SaveChangesAsync(cancellationToken);
        var memberName = await db.Members.AsNoTracking().Where(entry =>
                entry.OrganizationId == organizationId && entry.MemberId == item.MemberId)
            .Select(entry => new { entry.FirstName, entry.LastName, entry.CompanyName })
            .SingleOrDefaultAsync(cancellationToken);
        var reviewer = await db.Users.AsNoTracking().Where(user =>
                user.OrganizationId == organizationId && user.Id == actorId)
            .Select(user => new { user.FirstName, user.LastName, user.Email })
            .SingleOrDefaultAsync(cancellationToken);
        var reviewers = new Dictionary<Guid, string>();
        if (reviewer is not null)
            reviewers[actorId] = DisplayNameParts(reviewer.FirstName, reviewer.LastName, reviewer.Email);
        var attachments = await AttachmentMapAsync(organizationId, [item.MemberRequestId], cancellationToken);
        return ToRequestResponse(item,
            memberName is null ? "Mitglied" : DisplayNameParts(memberName.FirstName, memberName.LastName, memberName.CompanyName),
            reviewers, attachments.GetValueOrDefault(item.MemberRequestId));
    }

    /// <summary>Liefert ausschließlich eigene Bankverbindungen und Mandate des angemeldeten Mitglieds.</summary>
    public async Task<MemberPaymentDetailsResponse> GetPaymentDetailsAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var accounts = await db.MemberBankAccounts.AsNoTracking().Where(item =>
                item.OrganizationId == account.OrganizationId && item.PayerMemberId == account.MemberId &&
                item.ExternalPayerId == null)
            .OrderBy(item => item.MemberBankAccountId).ToListAsync(cancellationToken);
        var mandates = await db.DirectDebitMandates.AsNoTracking().Where(item =>
                item.OrganizationId == account.OrganizationId && item.PayerMemberId == account.MemberId &&
                item.ExternalPayerId == null)
            .OrderByDescending(item => item.GrantedAt).ThenBy(item => item.DirectDebitMandateId)
            .ToListAsync(cancellationToken);
        return new MemberPaymentDetailsResponse(
            accounts.Select(item => new MemberBankAccountResponse(item.MemberBankAccountId, item.Iban,
                item.AccountHolder, item.Bic, item.BankName)).ToArray(),
            mandates.Select(item => new MemberMandateResponse(item.DirectDebitMandateId, item.MemberBankAccountId,
                item.MandateReference, item.GrantedAt, item.ValidFrom, item.Status,
                !string.IsNullOrWhiteSpace(item.AuthorizationEvidence), item.RequiresReview)).ToArray());
    }

    /// <summary>Speichert die eigene Bankverbindung des zahlenden Mitglieds nach IBAN-Prüfung.</summary>
    public async Task<MemberBankAccountResponse> SaveBankAccountAsync(
        Guid memberAccountId, MemberBankAccountRequest request, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        var iban = NormalizeIban(request.Iban);
        if (iban is null || !DfbNetPaymentImporter.IsValidIban(iban))
            throw new ArgumentException("Die IBAN ist ungültig.");
        var holder = Normalize(request.AccountHolder);
        if (holder is null || holder.Length > 200)
            throw new ArgumentException("Der Kontoinhaber ist erforderlich und darf höchstens 200 Zeichen lang sein.");
        var bic = Normalize(request.Bic)?.ToUpperInvariant();
        if (bic is not null && (bic.Length is not (8 or 11) ||
            bic.Take(6).Any(character => character is < 'A' or > 'Z') ||
            bic.Skip(6).Any(character => !char.IsAsciiLetterOrDigit(character))))
            throw new ArgumentException("Der BIC ist ungültig.");
        var bankName = Normalize(request.BankName);
        if (bankName?.Length > 200) throw new ArgumentException("Der Bankname darf höchstens 200 Zeichen lang sein.");
        var existingAccounts = await db.MemberBankAccounts.Where(item =>
                item.OrganizationId == account.OrganizationId && item.PayerMemberId == account.MemberId &&
                item.ExternalPayerId == null)
            .OrderBy(item => item.MemberBankAccountId).ToListAsync(cancellationToken);
        var sameIban = existingAccounts.FirstOrDefault(item => item.Iban == iban);
        MemberBankAccount bankAccount;
        if (sameIban is not null)
        {
            sameIban.AccountHolder = holder;
            sameIban.Bic = bic;
            sameIban.BankName = bankName;
            bankAccount = sameIban;
        }
        else
        {
            var existing = existingAccounts.FirstOrDefault();
            var usedByMandate = existing is not null && await db.DirectDebitMandates.AnyAsync(item =>
                item.OrganizationId == account.OrganizationId && item.MemberBankAccountId == existing.MemberBankAccountId,
                cancellationToken);
            if (existing is null || usedByMandate)
            {
                bankAccount = new MemberBankAccount
                {
                    MemberBankAccountId = Guid.NewGuid(),
                    OrganizationId = account.OrganizationId,
                    PayerMemberId = account.MemberId,
                    Iban = iban,
                    AccountHolder = holder,
                    Bic = bic,
                    BankName = bankName
                };
                db.MemberBankAccounts.Add(bankAccount);
            }
            else
            {
                existing.Iban = iban;
                existing.AccountHolder = holder;
                existing.Bic = bic;
                existing.BankName = bankName;
                bankAccount = existing;
            }
        }
        if (member.HasNoBankAccount) member.HasNoBankAccount = false;
        await db.SaveChangesAsync(cancellationToken);
        return new MemberBankAccountResponse(bankAccount.MemberBankAccountId, bankAccount.Iban,
            bankAccount.AccountHolder, bankAccount.Bic, bankAccount.BankName);
    }

    /// <summary>Erteilt ein Online-Mandat für eine eigene Bankverbindung mit Nachweis.</summary>
    public async Task<MemberMandateResponse> CreateMandateAsync(
        Guid memberAccountId, CreateMemberMandateRequest request, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        if (request.MemberBankAccountId is null || request.MemberBankAccountId == Guid.Empty)
            throw new ArgumentException("MemberBankAccountId is required.");
        var bankAccount = await db.MemberBankAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.PayerMemberId == account.MemberId &&
            item.ExternalPayerId == null && item.MemberBankAccountId == request.MemberBankAccountId.Value,
            cancellationToken);
        if (bankAccount is null)
            throw new ArgumentException("Die ausgewählte Bankverbindung ist nicht verfügbar.");
        if (string.IsNullOrWhiteSpace(bankAccount.Iban) || !DfbNetPaymentImporter.IsValidIban(bankAccount.Iban))
            throw new ArgumentException("Die Bankverbindung besitzt keine gültige IBAN.");
        if (await db.DirectDebitMandates.AnyAsync(item => item.OrganizationId == account.OrganizationId &&
                item.PayerMemberId == account.MemberId && item.ExternalPayerId == null &&
                item.MemberBankAccountId == bankAccount.MemberBankAccountId &&
                item.Status == "Active" && !item.RequiresReview, cancellationToken))
            throw new ArgumentException("Für diese Bankverbindung besteht bereits ein aktives Mandat.");
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        string reference;
        do
        {
            var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
            var memberPart = (member.MemberNumber?.ToString() ?? member.MemberId.ToString("N")[..8]).PadLeft(4, '0');
            if (memberPart.Length > 10) memberPart = memberPart[..10];
            reference = $"MP-{memberPart}-{suffix}";
        } while (await db.DirectDebitMandates.AnyAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MandateReference == reference, cancellationToken));
        var evidence = JsonSerializer.Serialize(new
        {
            type = "OnlineSEPAMandate",
            acceptedAt = now,
            accountHolder = bankAccount.AccountHolder,
            iban = bankAccount.Iban,
            mandateReference = reference,
            text = "Hiermit erteile ich dem Verein ein SEPA-Lastschriftmandat für meine Bankverbindung."
        });
        var mandate = new DirectDebitMandate
        {
            DirectDebitMandateId = Guid.NewGuid(),
            OrganizationId = account.OrganizationId,
            PayerMemberId = account.MemberId,
            ExternalPayerId = null,
            MemberBankAccountId = bankAccount.MemberBankAccountId,
            MandateReference = reference,
            GrantedAt = today,
            ValidFrom = today,
            Status = "Active",
            AuthorizationEvidence = evidence,
            SourceIndicator = "Online",
            RequiresReview = false
        };
        db.DirectDebitMandates.Add(mandate);
        await db.SaveChangesAsync(cancellationToken);
        return new MemberMandateResponse(mandate.DirectDebitMandateId, mandate.MemberBankAccountId,
            mandate.MandateReference, mandate.GrantedAt, mandate.ValidFrom, mandate.Status, true, mandate.RequiresReview);
    }

    /// <summary>Liefert die eigenen Beitragsforderungen sowie SEPA-Abbuchungen und Stornierungen aus Beiträgen und Kursen schreibgeschützt.</summary>
    public async Task<MemberPaymentHistoryResponse> GetPaymentHistoryAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await LoadAccountAsync(memberAccountId, cancellationToken);
        var member = await LoadMemberAsync(account, cancellationToken);
        var claims = await db.ContributionClaims.AsNoTracking().Where(item =>
                item.OrganizationId == member.OrganizationId && item.MemberId == member.MemberId)
            .ToListAsync(cancellationToken);
        var claimResponses = new List<MemberContributionClaimResponse>();
        var payments = new List<MemberContributionPaymentResponse>();
        if (claims.Count > 0)
        {
            var groupIds = claims.Where(item => item.GroupId is not null)
                .Select(item => item.GroupId!.Value).Distinct().ToArray();
            var groupNames = groupIds.Length == 0 ? new Dictionary<Guid, string>() :
                await db.Groups.AsNoTracking().Where(item => item.OrganizationId == member.OrganizationId && groupIds.Contains(item.GroupId))
                    .ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
            var contributionGroupIds = claims.Select(item => item.ContributionGroupId).Distinct().ToArray();
            var contributionGroupNames = await db.ContributionGroups.AsNoTracking().Where(item =>
                    item.OrganizationId == member.OrganizationId && contributionGroupIds.Contains(item.ContributionGroupId))
                .ToDictionaryAsync(item => item.ContributionGroupId, item => item.Name, cancellationToken);
            var claimIds = claims.Select(item => item.ContributionClaimId).ToArray();
            var events = await db.ContributionClaimEvents.AsNoTracking().Where(item =>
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
                return new MemberContributionPaymentResponse(item.ContributionClaimEventId, item.ContributionClaimId, item.Kind,
                    GroupName(claim.GroupId), claim.ContributionYear, ContributionGroupName(claim.ContributionGroupId),
                    item.Amount, item.Currency, item.OccurredAt, item.Reason);
            }));
            foreach (var claim in claims)
            {
                if (claim.Status == "Paid" && claim.PaidAt is { } paidAt &&
                    !events.Any(item => item.ContributionClaimId == claim.ContributionClaimId && item.Kind == "Charge"))
                    payments.Add(new MemberContributionPaymentResponse(Guid.NewGuid(), claim.ContributionClaimId, "Charge",
                        GroupName(claim.GroupId), claim.ContributionYear, ContributionGroupName(claim.ContributionGroupId),
                        claim.Amount, claim.Currency, paidAt, null));
                if (claim.ReturnedAt is { } returnedAt &&
                    !events.Any(item => item.ContributionClaimId == claim.ContributionClaimId && item.Kind == "Return"))
                    payments.Add(new MemberContributionPaymentResponse(Guid.NewGuid(), claim.ContributionClaimId, "Return",
                        GroupName(claim.GroupId), claim.ContributionYear, ContributionGroupName(claim.ContributionGroupId),
                        claim.Amount, claim.Currency, returnedAt, claim.FailureReason));
            }
            claimResponses.AddRange(claims.OrderByDescending(item => item.ContributionYear)
                .ThenBy(item => ContributionGroupName(item.ContributionGroupId), StringComparer.CurrentCultureIgnoreCase)
                .Select(item => new MemberContributionClaimResponse(item.ContributionClaimId, item.GroupId, GroupName(item.GroupId),
                    item.ContributionYear, ContributionGroupName(item.ContributionGroupId), item.Amount, item.Currency,
                    item.Status, item.PaidAt, item.ReturnedAt, item.FailureReason)));
        }
        var courseEvents = await (from paymentEvent in db.CoursePaymentEvents.AsNoTracking()
            join enrollment in db.CourseEnrollments.AsNoTracking()
                on paymentEvent.CourseEnrollmentId equals enrollment.CourseEnrollmentId
            join course in db.Courses.AsNoTracking() on enrollment.CourseId equals course.CourseId
            where paymentEvent.OrganizationId == member.OrganizationId &&
                  enrollment.OrganizationId == member.OrganizationId && course.OrganizationId == member.OrganizationId &&
                  enrollment.MemberId == member.MemberId
            orderby paymentEvent.OccurredAt
            select new { paymentEvent, course.Title }).ToListAsync(cancellationToken);
        payments.AddRange(courseEvents.Select(item => new MemberContributionPaymentResponse(
            item.paymentEvent.CoursePaymentEventId, Guid.Empty, item.paymentEvent.Kind, "Kurs",
            item.paymentEvent.OccurredAt.Year, item.Title, item.paymentEvent.Amount, item.paymentEvent.Currency,
            item.paymentEvent.OccurredAt, item.paymentEvent.Reason, "Course")));
        return new MemberPaymentHistoryResponse(
            claimResponses.ToArray(),
            payments.OrderByDescending(item => item.OccurredAt).ToArray());
    }

    /// <summary>Lädt das zum angemeldeten Mitgliederkonto gehörende Mitgliedsprofil.</summary>
    private async Task<MemberAccount> LoadAccountAsync(Guid memberAccountId, CancellationToken cancellationToken) =>
        await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item => item.MemberAccountId == memberAccountId,
            cancellationToken) ?? throw new KeyNotFoundException("Mitgliederzugang nicht gefunden.");

    /// <summary>Lädt das Mitglied, das mit dem Konto verknüpft ist.</summary>
    private async Task<Member> LoadMemberAsync(MemberAccount account, CancellationToken cancellationToken) =>
        await db.Members.SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
            item.MemberId == account.MemberId && !item.IsDeleted, cancellationToken)
        ?? throw new KeyNotFoundException("Mitglied nicht gefunden.");

    /// <summary>Lädt oder erzeugt die persönlichen Portal-Einstellungen eines Mitglieds ohne Parallelkonflikte.</summary>
    private async Task<PortalPreference> EnsurePreferenceAsync(
        Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var preference = await db.PortalPreferences.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        if (preference is not null) return preference;
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        preference = await db.PortalPreferences.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        if (preference is null)
        {
            preference = new PortalPreference
            {
                PortalPreferenceId = Guid.NewGuid(),
                OrganizationId = organizationId,
                MemberId = memberId,
                NotificationSettings = JsonSerializer.Serialize(new Dictionary<string, bool> { ["email"] = true }),
                VisibleProfileFields = JsonSerializer.Serialize(DefaultVisibleFields),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            db.PortalPreferences.Add(preference);
            await db.SaveChangesAsync(cancellationToken);
        }
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return preference;
    }

    /// <summary>Prüft und wendet eine Profiländerung an; die Prüfung erfolgt vor jeder Änderung.</summary>
    private static void ValidateProfileUpdate(Member member, PortalPreference preference, MemberPortalProfileUpdateRequest request)
    {
        var allowed = ReadProfileFields(preference);
        if (request.FirstName is null && request.LastName is null && request.CompanyName is null &&
            request.BirthDate is null && request.Phone is null && request.Mobile is null && request.Address is null)
            throw new ArgumentException("Provide at least one profile field to update.");
        if ((request.FirstName is not null && !allowed.Contains("firstName")) ||
            (request.LastName is not null && !allowed.Contains("lastName")) ||
            (request.CompanyName is not null && !allowed.Contains("companyName")) ||
            (request.BirthDate is not null && !allowed.Contains("birthDate")) ||
            (request.Phone is not null && !allowed.Contains("phone")) ||
            (request.Mobile is not null && !allowed.Contains("mobile")) ||
            (request.Address is not null && !allowed.Contains("address")))
            throw new UnauthorizedAccessException("Mindestens ein Profilfeld ist für die Selbstbearbeitung nicht freigegeben.");
        if (request.FirstName?.Trim().Length > 100 || request.LastName?.Trim().Length > 100 ||
            request.CompanyName?.Trim().Length > 200 || request.Phone?.Trim().Length > 100 ||
            request.Mobile?.Trim().Length > 100)
            throw new ArgumentException("One or more profile fields exceed the maximum length.");
        if (request.BirthDate > DateOnly.FromDateTime(DateTime.UtcNow))
            throw new ArgumentException("Das Geburtsdatum darf nicht in der Zukunft liegen.");
        if (request.Address?.Street?.Trim().Length > 200 || request.Address?.City?.Trim().Length > 200 ||
            request.Address?.PostalCode?.Trim().Length > 200)
            throw new ArgumentException("Die Adresse überschreitet die maximale Länge.");
    }

    /// <summary>Übernimmt eine geprüfte Profiländerung in das Mitgliedsprofil.</summary>
    private static void ApplyProfileUpdate(Member member, MemberPortalProfileUpdateRequest request)
    {
        if (request.FirstName is not null) member.FirstName = Normalize(request.FirstName);
        if (request.LastName is not null) member.LastName = Normalize(request.LastName);
        if (request.CompanyName is not null) member.CompanyName = Normalize(request.CompanyName);
        if (request.BirthDate is { } birthDate) member.BirthDate = birthDate;
        if (request.Phone is not null) member.Phone = Normalize(request.Phone);
        if (request.Mobile is not null) member.Mobile = Normalize(request.Mobile);
        if (request.Address is { } address)
            member.Address = new MemberAddress
            {
                Street = Normalize(address.Street),
                City = Normalize(address.City),
                PostalCode = Normalize(address.PostalCode)
            };
    }

    /// <summary>Wendet eine genehmigte Datenänderung aus einem Antrag auf das Mitgliedsprofil an.</summary>
    private static void ApplyRequestDataChange(Member member, IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("firstName", out var firstName)) member.FirstName = ValidateLength(firstName, 100, "Vorname");
        if (payload.TryGetValue("lastName", out var lastName)) member.LastName = ValidateLength(lastName, 100, "Nachname");
        if (payload.TryGetValue("companyName", out var companyName)) member.CompanyName = ValidateLength(companyName, 200, "Firmenname");
        if (payload.TryGetValue("phone", out var phone)) member.Phone = ValidateLength(phone, 100, "Telefon");
        if (payload.TryGetValue("mobile", out var mobile)) member.Mobile = ValidateLength(mobile, 100, "Mobil");
        if (payload.TryGetValue("birthDate", out var birthDateValue))
        {
            if (string.IsNullOrWhiteSpace(birthDateValue)) member.BirthDate = null;
            else if (DateOnly.TryParseExact(birthDateValue.Trim(), "yyyy-MM-dd", out var parsed))
                member.BirthDate = parsed;
            else throw new ArgumentException("Ungültiges Geburtsdatum im Antrag.");
        }
        var street = payload.GetValueOrDefault("street") ?? payload.GetValueOrDefault("addressStreet");
        var city = payload.GetValueOrDefault("city") ?? payload.GetValueOrDefault("addressCity");
        var postalCode = payload.GetValueOrDefault("postalCode") ?? payload.GetValueOrDefault("addressPostalCode");
        if (street is not null || city is not null || postalCode is not null)
        {
            member.Address ??= new MemberAddress();
            if (street is not null) member.Address.Street = ValidateLength(street, 200, "Straße");
            if (city is not null) member.Address.City = ValidateLength(city, 200, "Ort");
            if (postalCode is not null) member.Address.PostalCode = ValidateLength(postalCode, 200, "Postleitzahl");
        }
    }

    /// <summary>Prüft eine optionale Textlänge und liefert den bereinigten Wert.</summary>
    private static string? ValidateLength(string? value, int maximum, string label)
    {
        var normalized = Normalize(value);
        if (normalized?.Length > maximum)
            throw new ArgumentException($"{label} darf höchstens {maximum} Zeichen lang sein.");
        return normalized;
    }

    /// <summary>Normalisiert die Antragsdaten und prüft Schlüssel sowie Wertlängen.</summary>
    private static Dictionary<string, string?> NormalizePayload(IReadOnlyDictionary<string, string?>? payload)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (payload is null) return result;
        if (payload.Count > 100) throw new ArgumentException("Zu viele Antragsfelder.");
        foreach (var entry in payload)
        {
            var key = entry.Key?.Trim() ?? "";
            if (key.Length == 0 || key.Length > 100 || entry.Value?.Length > 2000)
                throw new ArgumentException("Ungültige Antragsdaten.");
            result[key] = entry.Value;
        }
        return result;
    }

    /// <summary>Liest gespeicherte Antragsdaten defensiv als Wörterbuch.</summary>
    private static Dictionary<string, string?> ReadPayload(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Liest gespeicherte Profilfreigaben defensiv und begrenzt sie auf unterstützte Felder.</summary>
    private static string[] ReadProfileFields(PortalPreference preference)
    {
        try
        {
            var fields = JsonSerializer.Deserialize<string[]>(preference.VisibleProfileFields) ?? DefaultVisibleFields;
            return fields.Where(field => SupportedProfileFields.Contains(field, StringComparer.Ordinal))
                .Distinct(StringComparer.Ordinal).ToArray();
        }
        catch (JsonException)
        {
            return DefaultVisibleFields;
        }
    }

    /// <summary>Liest Benachrichtigungseinstellungen defensiv und ergänzt die Standardeinstellung.</summary>
    internal static Dictionary<string, bool> ReadNotificationSettings(PortalPreference preference)
    {
        var settings = new Dictionary<string, bool>(StringComparer.Ordinal) { ["email"] = true };
        try
        {
            var stored = JsonSerializer.Deserialize<Dictionary<string, bool>>(preference.NotificationSettings);
            if (stored is not null)
                foreach (var entry in stored) settings[entry.Key] = entry.Value;
        }
        catch (JsonException) { /* Standardwerte beibehalten */ }
        return settings;
    }

    /// <summary>Erzeugt das Profil mit seinen bearbeitbaren Feldern, Einstellungen und schreibgeschützten Ehrungen.</summary>
    private async Task<MemberPortalProfileResponse> ToProfileResponseAsync(
        Member member, PortalPreference preference, CancellationToken cancellationToken)
    {
        var honors = await (from assignment in db.MemberHonors.AsNoTracking()
            join honor in db.Honors.AsNoTracking()
                on new { assignment.OrganizationId, assignment.HonorId } equals new { honor.OrganizationId, honor.HonorId }
            where assignment.OrganizationId == member.OrganizationId && assignment.MemberId == member.MemberId
            select new MemberPortalHonorResponse(honor.HonorId, honor.Name, honor.Description, assignment.AwardedAt))
            .ToListAsync(cancellationToken);
        var orderedHonors = honors.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.HonorId).ToArray();
        return new(member.MemberId, member.MemberType, member.FirstName, member.LastName, member.CompanyName,
            member.BirthDate,
            member.Address is null ? null : new MemberAddressResponse(member.Address.Street, member.Address.City,
                member.Address.PostalCode),
            member.Phone, member.Mobile, ReadProfileFields(preference), ReadNotificationSettings(preference),
            orderedHonors, member.MemberNumber);
    }

    /// <summary>Wandelt eine gespeicherte Portal-Einstellung in die API-Antwort um.</summary>
    private static PortalPreferenceResponse ToPreferenceResponse(PortalPreference preference) =>
        new(ReadProfileFields(preference), ReadNotificationSettings(preference));

    /// <summary>Ermittelt Anzeigenamen der prüfenden Administrationskonten.</summary>
    private async Task<Dictionary<Guid, string>> ReviewerNamesAsync(
        Guid organizationId, IReadOnlyList<MemberRequest> requests, CancellationToken cancellationToken)
    {
        var ids = requests.Where(item => item.ReviewedBy != null).Select(item => item.ReviewedBy!.Value).Distinct().ToArray();
        if (ids.Length == 0) return [];
        var rows = await db.Users.AsNoTracking()
            .Where(user => user.OrganizationId == organizationId && ids.Contains(user.Id))
            .Select(user => new { user.Id, user.FirstName, user.LastName, user.Email })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(user => user.Id,
            user => DisplayNameParts(user.FirstName, user.LastName, user.Email));
    }

    /// <summary>Wandelt einen Antrag in die API-Antwort um.</summary>
    private static MemberRequestResponse ToRequestResponse(
        MemberRequest item, string memberName, Dictionary<Guid, string> reviewers,
        IReadOnlyList<MemberRequestAttachmentResponse>? attachments = null)
    {
        var reviewedByName = item.ReviewedBy is { } reviewerId ? reviewers.GetValueOrDefault(reviewerId) : null;
        var payload = ReadPayload(item.Payload);
        var amount = payload.TryGetValue("amount", out var amountText) &&
            decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedAmount)
            ? parsedAmount : (decimal?)null;
        return new MemberRequestResponse(item.MemberRequestId, item.MemberId, memberName, item.RequestType,
            payload, item.SubmittedAt, item.Status, item.ReviewedBy, reviewedByName,
            item.ReviewedAt, item.DecisionNote, amount, attachments ?? []);
    }

    /// <summary>Lädt die Belegmetadaten mehrerer Anträge gruppiert nach Antragskennung.</summary>
    private async Task<Dictionary<Guid, IReadOnlyList<MemberRequestAttachmentResponse>>> AttachmentMapAsync(
        Guid organizationId, IEnumerable<Guid> requestIds, CancellationToken cancellationToken)
    {
        var ids = requestIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var rows = await db.MemberRequestAttachments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId &&
                item.MemberRequestId != null && ids.Contains(item.MemberRequestId.Value))
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.MemberRequestAttachmentId)
            .Select(item => new
            {
                RequestId = item.MemberRequestId!.Value,
                Attachment = new MemberRequestAttachmentResponse(item.MemberRequestAttachmentId,
                    item.FileName, item.MimeType, item.SizeBytes)
            })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.RequestId).ToDictionary(group => group.Key,
            group => (IReadOnlyList<MemberRequestAttachmentResponse>)group.Select(row => row.Attachment).ToArray());
    }

    /// <summary>Prüft und normalisiert einen Eurobetrag mit höchstens zwei Nachkommastellen.</summary>
    private static decimal ParseAmount(string? raw)
    {
        var text = raw?.Trim() ?? "";
        if (text.Length == 0)
            throw new ArgumentException("Der Betrag ist erforderlich.");
        if (!Regex.IsMatch(text, @"^\d{1,6}([.,]\d{1,2})?$"))
            throw new ArgumentException("Der Betrag muss größer als 0 und höchstens 999.999,99 Euro betragen und darf höchstens zwei Nachkommastellen haben.");
        var normalized = text.Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
            amount <= 0)
            throw new ArgumentException("Der Betrag muss größer als 0 sein.");
        if (amount > MemberRequestAttachmentValidator.MaximumAmount)
            throw new ArgumentException("Der Betrag darf höchstens 999.999,99 Euro betragen.");
        return amount;
    }

    /// <summary>Protokolliert die Einreichung eines Antrags samt Belegen ohne personenbezogene Dateiinhalte.</summary>
    private async Task AddSubmissionAuditAsync(
        Guid organizationId, MemberRequest item, IReadOnlyList<MemberRequestAttachment>? attachments,
        CancellationToken cancellationToken)
    {
        var administratorId = await FirstAdministratorIdAsync(organizationId, cancellationToken);
        if (administratorId == Guid.Empty) return;
        var count = attachments?.Count ?? 0;
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            EntityType = "MemberRequest",
            EntityId = item.MemberRequestId,
            Action = "MemberRequestSubmitted",
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = count > 0
                ? $"Auslagenersatz-Antrag mit {count} Beleg(en) eingereicht."
                : "Mitgliedsantrag eingereicht."
        });
        if (attachments is null) return;
        foreach (var attachment in attachments)
            db.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AdministratorId = administratorId,
                EntityType = "MemberRequestAttachment",
                EntityId = attachment.MemberRequestAttachmentId,
                Action = "MemberRequestAttachmentAdded",
                OccurredAt = attachment.CreatedAt,
                ChangeSummary = $"Beleg {attachment.FileName} zum Antrag hinzugefügt."
            });
    }

    /// <summary>Ermittelt das erste Administrationskonto der Organisation für die Protokollierung.</summary>
    private async Task<Guid> FirstAdministratorIdAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Id).Select(item => item.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Erzeugt den Anzeigenamen eines Mitglieds aus Firma oder Personendaten.</summary>
    private static string DisplayName(Member member) =>
        !string.IsNullOrWhiteSpace(member.CompanyName)
            ? member.CompanyName
            : DisplayNameParts(member.FirstName, member.LastName, member.PrimaryEmail);

    /// <summary>Erzeugt einen Anzeigenamen aus Namensteilen oder der E-Mail-Adresse.</summary>
    private static string DisplayNameParts(string? firstName, string? lastName, string? email)
    {
        var name = string.Join(" ", new[] { firstName, lastName }.Where(part => !string.IsNullOrWhiteSpace(part))).Trim();
        return name.Length > 0 ? name : (string.IsNullOrWhiteSpace(email) ? "Unbekannt" : email);
    }

    /// <summary>Normalisiert eine IBAN oder liefert null bei leerer Eingabe.</summary>
    private static string? NormalizeIban(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null :
            string.Concat(value.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();

    /// <summary>Kürzt leere optionale Zeichenketten auf null.</summary>
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
