using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Liest und korrigiert geschützte Bankdaten und Mandate sowie deren Quellhistorie.</summary>
public sealed class DfbNetPaymentDetailsService(WeVereinDbContext db) : IDfbNetPaymentDetailsService
{
    /// <summary>Beschränkt die Finanzansicht auf das Mitglied und dessen aktuellen vereinsinternen oder externen Zahler.</summary>
    public async Task<DfbNetPaymentDetailsResponse?> GetAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        if (!await db.Members.AsNoTracking().AnyAsync(item => item.OrganizationId == organizationId &&
            item.MemberId == memberId && !item.IsDeleted, cancellationToken)) return null;
        var payer = await db.ContributionPayerAssignments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        var payerMemberId = payer?.PayerMemberId;
        var externalPayerId = payer?.ExternalPayerId;
        var accounts = await db.MemberBankAccounts.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            (item.PayerMemberId == memberId || (payerMemberId != null && item.PayerMemberId == payerMemberId) ||
             (externalPayerId != null && item.ExternalPayerId == externalPayerId)))
            .ToListAsync(cancellationToken);
        var mandates = await db.DirectDebitMandates.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            (item.PayerMemberId == memberId || (payerMemberId != null && item.PayerMemberId == payerMemberId) ||
             (externalPayerId != null && item.ExternalPayerId == externalPayerId)))
            .ToListAsync(cancellationToken);
        var sources = await db.DfbNetImportSources.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId)
            .OrderByDescending(item => item.ImportedAt).Select(item => new { item.ImportedAt, item.SourceData }).ToListAsync(cancellationToken);
        var mandateIds = mandates.Select(item => item.DirectDebitMandateId).ToArray();
        var documentRows = await db.DirectDebitMandateDocuments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && mandateIds.Contains(item.DirectDebitMandateId))
            .Select(item => new { item.DirectDebitMandateId, item.FileName, item.ContentType, item.UploadedAt })
            .ToListAsync(cancellationToken);
        var documents = documentRows.ToDictionary(item => item.DirectDebitMandateId,
            item => new DfbNetMandateDocumentResponse(item.FileName, item.ContentType, item.UploadedAt));
        return new DfbNetPaymentDetailsResponse(accounts.Select(item =>
            new DfbNetBankAccountResponse(item.MemberBankAccountId, item.PayerMemberId, item.ExternalPayerId,
                item.Iban, item.AccountHolder, item.Bic, item.BankName, Version(item))).ToArray(),
            mandates.Select(item => new DfbNetMandateResponse(item.DirectDebitMandateId, item.PayerMemberId, item.ExternalPayerId,
                item.MemberBankAccountId, item.MandateReference, item.GrantedAt, item.ValidFrom, item.Status,
                item.SourceIndicator, item.RequiresReview, Version(item))
            {
                Document = documents.GetValueOrDefault(item.DirectDebitMandateId)
            }).ToArray(), sources.Select(item =>
            new DfbNetSourceResponse(item.ImportedAt, JsonSerializer.Deserialize<Dictionary<string, string>>(item.SourceData)
                ?? throw new InvalidOperationException("Die gespeicherte Importhistorie ist ungültig."))).ToArray());
    }

    /// <summary>Korrigiert bestätigte Felder gemeinsam oder löscht einen bestätigten Datensatz nach Versionsprüfung.</summary>
    public async Task<bool> CorrectAsync(Guid organizationId, Guid actorId, Guid memberId, string kind, Guid id,
        DfbNetPaymentCorrectionRequest request, CancellationToken cancellationToken)
    {
        var changes = request.Changes is { Count: > 0 } ? request.Changes : null;
        if (!request.Confirmed || string.IsNullOrWhiteSpace(request.Version) ||
            (changes is null && string.IsNullOrWhiteSpace(request.Field)) ||
            (changes is not null && !string.IsNullOrWhiteSpace(request.Field)))
            throw new ArgumentException("Version, Feld oder Änderungen und ausdrückliche Bestätigung sind erforderlich.");
        if (changes is not null && changes.Keys.Any(key => string.IsNullOrWhiteSpace(key)))
            throw new ArgumentException("Die Feldnamen der Änderungen dürfen nicht leer sein.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var details = await GetAsync(organizationId, memberId, cancellationToken);
        if (details is null) return false;
        var value = string.IsNullOrWhiteSpace(request.Value) ? null : request.Value.Trim();
        if (kind == "accounts")
        {
            if (!details.Accounts.Any(item => item.Id == id)) return false;
            var account = await db.MemberBankAccounts.SingleAsync(item => item.OrganizationId == organizationId &&
                item.MemberBankAccountId == id, cancellationToken);
            EnsureVersion(Version(account), request.Version);
            if (changes is null && request.Field == "delete")
            {
                if (await db.DirectDebitMandates.AnyAsync(item => item.OrganizationId == organizationId &&
                    item.MemberBankAccountId == id, cancellationToken))
                    throw new DfbNetImportConflictException("Die Bankverbindung wird von einem Mandat verwendet und kann nicht gelöscht werden.");
                db.MemberBankAccounts.Remove(account);
            }
            else
            {
                var changedFields = changes is null ? [request.Field] : changes.Keys.ToArray();
                if (changedFields.Any(field => field == "iban") &&
                    await db.DirectDebitMandates.AnyAsync(item => item.OrganizationId == organizationId &&
                        item.MemberBankAccountId == id && !item.RequiresReview, cancellationToken))
                    throw new DfbNetImportConflictException("Markieren Sie zuerst jedes verknüpfte Mandat einzeln zur Prüfung, bevor Sie die IBAN ändern.");
                if (changes is null) CorrectAccount(account, request.Field, value);
                else CorrectAccountFields(account, changes);
                if (await db.MemberBankAccounts.AnyAsync(item => item.OrganizationId == organizationId &&
                    item.MemberBankAccountId != id && item.PayerMemberId == account.PayerMemberId &&
                    item.ExternalPayerId == account.ExternalPayerId &&
                    account.Iban != null && item.Iban == account.Iban, cancellationToken))
                    throw new DfbNetImportConflictException("Diese Bankverbindung ist für den Zahler bereits vorhanden.");
            }
        }
        else if (kind == "mandates")
        {
            if (!details.Mandates.Any(item => item.Id == id)) return false;
            var mandate = await db.DirectDebitMandates.SingleAsync(item => item.OrganizationId == organizationId &&
                item.DirectDebitMandateId == id, cancellationToken);
            EnsureVersion(Version(mandate), request.Version);
            if (mandate.AuthorizationEvidence is not null)
                throw new DfbNetImportConflictException("Ein Mandat mit gespeichertem Erteilungsnachweis kann hier nicht verändert oder gelöscht werden.");
            if (changes is null && request.Field == "delete") db.DirectDebitMandates.Remove(mandate);
            else
            {
                if (changes is null) CorrectMandate(mandate, request.Field, value);
                else foreach (var change in changes)
                    CorrectMandate(mandate, change.Key, string.IsNullOrWhiteSpace(change.Value) ? null : change.Value.Trim());
                if (await db.DirectDebitMandates.AnyAsync(item => item.OrganizationId == organizationId &&
                    item.DirectDebitMandateId != id && item.MandateReference == mandate.MandateReference, cancellationToken))
                    throw new DfbNetImportConflictException("Diese Mandatsreferenz ist bereits vergeben.");
            }
        }
        else throw new ArgumentException("Die Art der Finanzdaten ist ungültig.");
        db.AuditEntries.Add(new AuditEntry { AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId,
            AdministratorId = actorId, EntityType = kind == "accounts" ? "MemberBankAccount" : "DirectDebitMandate",
            EntityId = id, Action = request.Field == "delete" ? "PaymentDataDeleted" : "PaymentDataCorrected",
            ChangeSummary = "Finanzangabe nach ausdrücklicher Bestätigung bearbeitet.", OccurredAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Liest das Mandatsformular nur für ein Mitglied mit Zugriff auf das zugehörige Mandat.</summary>
    public async Task<DfbNetMandateDocumentContent?> GetMandateDocumentAsync(Guid organizationId, Guid memberId, Guid mandateId,
        CancellationToken cancellationToken)
    {
        if (!await CanAccessMandateAsync(organizationId, memberId, mandateId, cancellationToken)) return null;
        return await db.DirectDebitMandateDocuments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.DirectDebitMandateId == mandateId)
            .Select(item => new DfbNetMandateDocumentContent(item.FileName, item.ContentType, item.FileData))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Speichert oder ersetzt das Mandatsformular und protokolliert nur die Metadaten.</summary>
    public async Task<bool> SaveMandateDocumentAsync(Guid organizationId, Guid actorId, Guid memberId, Guid mandateId,
        string fileName, string contentType, byte[] data, CancellationToken cancellationToken)
    {
        if (data.Length == 0 || data.Length > MandateDocumentValidator.MaximumSizeBytes) return false;
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        if (!await CanAccessMandateAsync(organizationId, memberId, mandateId, cancellationToken)) return false;
        var document = await db.DirectDebitMandateDocuments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.DirectDebitMandateId == mandateId, cancellationToken);
        if (document is null)
        {
            document = new DirectDebitMandateDocument
            {
                DirectDebitMandateId = mandateId,
                OrganizationId = organizationId,
                FileName = fileName,
                ContentType = contentType,
                FileData = data,
                UploadedAt = DateTimeOffset.UtcNow
            };
            db.DirectDebitMandateDocuments.Add(document);
        }
        else
        {
            document.FileName = fileName;
            document.ContentType = contentType;
            document.FileData = data;
            document.UploadedAt = DateTimeOffset.UtcNow;
        }
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "DirectDebitMandate", EntityId = mandateId, Action = "MandateDocumentUploaded",
            ChangeSummary = "Mandatsformular hochgeladen.", OccurredAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Prüft, ob das Mitglied oder sein aktueller Zahler auf das Mandat zugreifen darf.</summary>
    private async Task<bool> CanAccessMandateAsync(Guid organizationId, Guid memberId, Guid mandateId, CancellationToken cancellationToken)
    {
        if (!await db.Members.AsNoTracking().AnyAsync(item => item.OrganizationId == organizationId &&
            item.MemberId == memberId && !item.IsDeleted, cancellationToken)) return false;
        var payer = await db.ContributionPayerAssignments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        return await db.DirectDebitMandates.AsNoTracking().AnyAsync(item =>
            item.OrganizationId == organizationId && item.DirectDebitMandateId == mandateId &&
            (item.PayerMemberId == memberId ||
             (payer != null && payer.PayerMemberId != null && item.PayerMemberId == payer.PayerMemberId) ||
             (payer != null && payer.ExternalPayerId != null && item.ExternalPayerId == payer.ExternalPayerId)),
            cancellationToken);
    }

    /// <summary>Prüft und ändert ein einzelnes Bankfeld unter Wahrung der Kontokennzeichnung.</summary>
    private static void CorrectAccount(MemberBankAccount account, string field, string? value)
    {
        ApplyAccountField(account, field, value);
        ValidateAccount(account);
    }

    /// <summary>Übernimmt mehrere Bankfeldänderungen und prüft anschließend den gemeinsamen Endzustand.</summary>
    private static void CorrectAccountFields(MemberBankAccount account, IReadOnlyDictionary<string, string?> changes)
    {
        foreach (var change in changes)
            ApplyAccountField(account, change.Key, string.IsNullOrWhiteSpace(change.Value) ? null : change.Value.Trim());
        ValidateAccount(account);
    }

    /// <summary>Weist ein einzelnes Bankfeld zu, ohne die feldübergreifenden Regeln zu prüfen.</summary>
    private static void ApplyAccountField(MemberBankAccount account, string field, string? value)
    {
        switch (field)
        {
            case "iban": account.Iban = value is null ? null : string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant(); break;
            case "accountHolder": account.AccountHolder = value; break;
            case "bic": account.Bic = value?.ToUpperInvariant(); break;
            case "bankName": account.BankName = value; break;
            default: throw new ArgumentException("Das Bankfeld kann nicht bearbeitet werden.");
        }
    }

    /// <summary>Validiert IBAN, Inhaber, BIC und Feldlängen des Bankdatensatzes.</summary>
    private static void ValidateAccount(MemberBankAccount account)
    {
        if (account.Iban is not null && !IsValidIban(account.Iban))
            throw new ArgumentException("Die IBAN ist ungültig.");
        if (account.Iban is null && account.AccountHolder is null)
            throw new ArgumentException("Eine IBAN oder ein Kontoinhaber sind erforderlich.");
        if (account.AccountHolder?.Length > 200 || account.BankName?.Length > 200)
            throw new ArgumentException("Der Wert ist zu lang.");
        if (account.Bic is not null && (account.Bic.Length is not (8 or 11) ||
            account.Bic.Take(6).Any(c => c is < 'A' or > 'Z') || account.Bic.Skip(6).Any(c => !char.IsAsciiLetterOrDigit(c))))
            throw new ArgumentException("Der BIC ist ungültig.");
    }

    /// <summary>Validiert und ändert ein einzelnes Mandatsfeld ohne Veränderung seiner Zahlerzuordnung.</summary>
    private static void CorrectMandate(DirectDebitMandate mandate, string field, string? value)
    {
        switch (field)
        {
            case "reference":
                if (value is null || value.Length > 200) throw new ArgumentException("Eine Mandatsreferenz mit höchstens 200 Zeichen ist erforderlich.");
                mandate.MandateReference = value;
                break;
            case "grantedAt": mandate.GrantedAt = ParseDate(value); break;
            case "validFrom": mandate.ValidFrom = ParseDate(value); break;
            case "sourceIndicator":
                if (value?.Length > 200) throw new ArgumentException("Das Mandatsmerkmal ist zu lang.");
                mandate.SourceIndicator = value;
                break;
            case "requiresReview":
                if (!bool.TryParse(value, out var review)) throw new ArgumentException("Der Prüfstatus ist ungültig.");
                mandate.RequiresReview = review;
                break;
            default: throw new ArgumentException("Das Mandatsfeld kann nicht bearbeitet werden.");
        }
    }

    /// <summary>Liest ein optionales Datum im eindeutigen ISO-Format.</summary>
    private static DateOnly? ParseDate(string? value) =>
        value is null ? null : DateOnly.TryParseExact(value, "yyyy-MM-dd", out var date)
            ? date : throw new ArgumentException("Das Datum muss im Format JJJJ-MM-TT angegeben werden.");

    /// <summary>Prüft Grundformat und ISO-13616-Prüfziffer der normalisierten IBAN.</summary>
    private static bool IsValidIban(string iban)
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

    /// <summary>Berechnet die Version aus dem vollständigen gespeicherten Zustand des Datensatzes.</summary>
    private static string Version<T>(T item) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(item))));

    /// <summary>Verhindert das Überschreiben seit der Anzeige veränderter Finanzdaten.</summary>
    private static void EnsureVersion(string current, string requested)
    {
        if (!string.Equals(current, requested, StringComparison.Ordinal))
            throw new DfbNetImportConflictException("Die Finanzdaten wurden inzwischen geändert. Bitte laden Sie sie erneut.");
    }
}
