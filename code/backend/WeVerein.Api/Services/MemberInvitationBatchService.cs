using System.Net.Mail;
using System.Net.Sockets;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Ermittelt Empfänger, speichert Einladungsläufe und verarbeitet sie im Hintergrund mithilfe der bestehenden Einzel-Einladungslogik.</summary>
public sealed class MemberInvitationBatchService(
    WeVereinDbContext db,
    IMemberAccessService access,
    ISmtpSettingsService smtpSettings) : IMemberInvitationBatchService
{
    /// <summary>Ermittelt Empfänger und übersprungene Mitglieder einer Auswahl, ohne Daten zu verändern.</summary>
    public async Task<MemberInvitationPreviewResponse> PreviewAsync(
        Guid organizationId, MemberInvitationSelectionRequest request, CancellationToken cancellationToken)
    {
        ValidateSelection(request.Filter, request.MemberIds, request.SelectAll, request.ExcludedMemberIds);
        await ValidateGroupAsync(organizationId, request.Filter!, cancellationToken);
        await ValidateHonorsAsync(organizationId, request.Filter!, cancellationToken);
        var members = await ResolveSelectionAsync(organizationId, request.Filter!, request.MemberIds, request.SelectAll,
            request.ExcludedMemberIds, cancellationToken);
        var evaluations = await EvaluateAsync(organizationId, members, cancellationToken);
        var recipients = evaluations.Where(item => item.Reason is null)
            .Select(item => new MemberInvitationRecipientResponse(item.Member.MemberId,
                MemberPortalAccess.DisplayName(item.Member), item.Email!)).ToList();
        var skipped = evaluations.Where(item => item.Reason is not null)
            .Select(item => new MemberInvitationSkippedResponse(item.Member.MemberId,
                MemberPortalAccess.DisplayName(item.Member), item.Email, item.Reason!)).ToList();
        return new MemberInvitationPreviewResponse(recipients.Count, skipped.Count, recipients, skipped);
    }

    /// <summary>Legt nach ausdrücklicher Bestätigung einen neuen Einladungslauf für eine Auswahl an.</summary>
    public async Task<MemberInvitationBatchResponse> StartAsync(
        Guid organizationId, Guid actorId, MemberInvitationBatchCreateRequest request, CancellationToken cancellationToken)
    {
        if (!request.Confirmed) throw new ArgumentException("Der Versand muss ausdrücklich bestätigt werden.");
        ValidateSelection(request.Filter, request.MemberIds, request.SelectAll, request.ExcludedMemberIds);
        await ValidateGroupAsync(organizationId, request.Filter!, cancellationToken);
        await ValidateHonorsAsync(organizationId, request.Filter!, cancellationToken);
        await EnsureSmtpConfiguredAsync(organizationId, cancellationToken);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        if (await HasActiveBatchAsync(organizationId, cancellationToken))
            throw new MemberInvitationConflictException("Für diese Organisation läuft bereits ein Einladungslauf.");
        var members = await ResolveSelectionAsync(organizationId, request.Filter!, request.MemberIds, request.SelectAll,
            request.ExcludedMemberIds, cancellationToken);
        var evaluations = await EvaluateAsync(organizationId, members, cancellationToken);
        if (evaluations.All(item => item.Reason is not null))
            throw new ArgumentException("Die Auswahl enthält keine Empfänger für eine Einladung.");
        var now = DateTimeOffset.UtcNow;
        var batch = new MemberInvitationBatch
        {
            MemberInvitationBatchId = Guid.NewGuid(),
            OrganizationId = organizationId,
            CreatedBy = actorId,
            CreatedAt = now,
            Status = "Queued"
        };
        var items = evaluations.Select(evaluation => new MemberInvitationBatchItem
        {
            MemberInvitationBatchItemId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberInvitationBatchId = batch.MemberInvitationBatchId,
            MemberId = evaluation.Member.MemberId,
            Email = evaluation.Email,
            Status = evaluation.Reason is null ? "Pending" : "Skipped",
            Reason = evaluation.Reason,
            ProcessedAt = evaluation.Reason is null ? null : now
        }).ToList();
        db.MemberInvitationBatches.Add(batch);
        db.MemberInvitationBatchItems.AddRange(items);
        AddBatchAudit(organizationId, actorId, batch.MemberInvitationBatchId, "MemberInvitationBatchStarted",
            $"Einladungslauf gestartet: {items.Count} Mitglieder ({items.Count(item => item.Status == "Pending")} Empfänger).");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToResponse(batch, items);
    }

    /// <summary>Listet die Einladungsläufe einer Organisation absteigend nach Erstellungszeitpunkt.</summary>
    public async Task<IReadOnlyList<MemberInvitationBatchResponse>> ListAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var batches = await db.MemberInvitationBatches.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.MemberInvitationBatchId)
            .ToListAsync(cancellationToken);
        if (batches.Count == 0) return [];
        var batchIds = batches.Select(item => item.MemberInvitationBatchId).ToArray();
        var statuses = await db.MemberInvitationBatchItems.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && batchIds.Contains(item.MemberInvitationBatchId))
            .Select(item => new { item.MemberInvitationBatchId, item.Status }).ToListAsync(cancellationToken);
        var counts = statuses.GroupBy(item => item.MemberInvitationBatchId)
            .ToDictionary(group => group.Key, group => BuildCounts(group.Select(item => item.Status)));
        return batches.Select(batch => ToResponse(batch, counts.GetValueOrDefault(batch.MemberInvitationBatchId)
            ?? new MemberInvitationBatchCountsResponse(0, 0, 0, 0, 0))).ToList();
    }

    /// <summary>Liefert einen Einladungslauf samt Ergebnis je Empfänger aus der eigenen Organisation.</summary>
    public async Task<MemberInvitationBatchDetailResponse?> GetAsync(
        Guid organizationId, Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await db.MemberInvitationBatches.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MemberInvitationBatchId == batchId,
                cancellationToken);
        if (batch is null) return null;
        var items = await db.MemberInvitationBatchItems.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberInvitationBatchId == batchId)
            .OrderBy(item => item.Email).ThenBy(item => item.MemberId).ToListAsync(cancellationToken);
        var memberIds = items.Select(item => item.MemberId).Distinct().ToArray();
        var members = await db.Members.AsNoTracking()
            .Where(member => member.OrganizationId == organizationId && memberIds.Contains(member.MemberId))
            .Select(member => new { member.MemberId, member.FirstName, member.LastName, member.CompanyName })
            .ToListAsync(cancellationToken);
        var names = members.ToDictionary(member => member.MemberId,
            member => MemberPortalAccess.DisplayName(member.FirstName, member.LastName, member.CompanyName));
        var resultItems = items.Select(item => new MemberInvitationBatchItemResponse(item.MemberId,
            names.GetValueOrDefault(item.MemberId, "Unbekanntes Mitglied"), item.Email, item.Status,
            item.Reason, item.ErrorMessage, item.ProcessedAt)).ToList();
        return new MemberInvitationBatchDetailResponse(ToResponse(batch, items), resultItems);
    }

    /// <summary>Startet nach Bestätigung einen neuen Lauf ausschließlich für fehlgeschlagene Empfänger eines Laufs.</summary>
    public async Task<MemberInvitationBatchResponse?> RetryFailedAsync(
        Guid organizationId, Guid actorId, Guid batchId, MemberInvitationBatchRetryRequest request, CancellationToken cancellationToken)
    {
        if (!request.Confirmed) throw new ArgumentException("Der erneute Versand muss ausdrücklich bestätigt werden.");
        var source = await db.MemberInvitationBatches.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MemberInvitationBatchId == batchId,
                cancellationToken);
        if (source is null) return null;
        if (source.Status is "Queued" or "Running")
            throw new MemberInvitationConflictException("Der Einladungslauf ist noch nicht abgeschlossen.");
        var failedItems = await db.MemberInvitationBatchItems.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberInvitationBatchId == batchId &&
                item.Status == "Failed")
            .OrderBy(item => item.MemberId).ToListAsync(cancellationToken);
        if (failedItems.Count == 0)
            throw new ArgumentException("Der Einladungslauf enthält keine fehlgeschlagenen Empfänger.");
        await EnsureSmtpConfiguredAsync(organizationId, cancellationToken);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        if (await HasActiveBatchAsync(organizationId, cancellationToken))
            throw new MemberInvitationConflictException("Für diese Organisation läuft bereits ein Einladungslauf.");
        var memberIds = failedItems.Select(item => item.MemberId).Distinct().ToArray();
        var members = await db.Members.AsNoTracking()
            .Where(member => member.OrganizationId == organizationId && memberIds.Contains(member.MemberId))
            .ToListAsync(cancellationToken);
        var evaluations = (await EvaluateAsync(organizationId, members, cancellationToken))
            .ToDictionary(item => item.Member.MemberId);
        var now = DateTimeOffset.UtcNow;
        var newBatch = new MemberInvitationBatch
        {
            MemberInvitationBatchId = Guid.NewGuid(),
            OrganizationId = organizationId,
            CreatedBy = actorId,
            CreatedAt = now,
            RetryOfMemberInvitationBatchId = source.MemberInvitationBatchId,
            Status = "Queued"
        };
        var newItems = new List<MemberInvitationBatchItem>();
        foreach (var failed in failedItems)
        {
            if (evaluations.TryGetValue(failed.MemberId, out var evaluation))
            {
                newItems.Add(new MemberInvitationBatchItem
                {
                    MemberInvitationBatchItemId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    MemberInvitationBatchId = newBatch.MemberInvitationBatchId,
                    MemberId = failed.MemberId,
                    Email = evaluation.Email ?? failed.Email,
                    Status = evaluation.Reason is null ? "Pending" : "Skipped",
                    Reason = evaluation.Reason,
                    ProcessedAt = evaluation.Reason is null ? null : now
                });
            }
            else
            {
                newItems.Add(new MemberInvitationBatchItem
                {
                    MemberInvitationBatchItemId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    MemberInvitationBatchId = newBatch.MemberInvitationBatchId,
                    MemberId = failed.MemberId,
                    Email = failed.Email,
                    Status = "Skipped",
                    Reason = "MemberDeleted",
                    ProcessedAt = now
                });
            }
        }
        if (newItems.All(item => item.Status != "Pending"))
            throw new ArgumentException("Die fehlgeschlagenen Empfänger sind nicht mehr einladbar.");
        db.MemberInvitationBatches.Add(newBatch);
        db.MemberInvitationBatchItems.AddRange(newItems);
        AddBatchAudit(organizationId, actorId, newBatch.MemberInvitationBatchId, "MemberInvitationBatchStarted",
            $"Einladungslauf erneut gestartet: {newItems.Count} Mitglieder ({newItems.Count(item => item.Status == "Pending")} Empfänger).");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToResponse(newBatch, newItems);
    }

    /// <summary>Verarbeitet alle wartenden oder unterbrochenen Einladungsläufe im Hintergrund.</summary>
    public async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        var pendingIds = await db.MemberInvitationBatches.AsNoTracking()
            .Where(item => item.Status == "Queued" || item.Status == "Running")
            .OrderBy(item => item.CreatedAt).Select(item => item.MemberInvitationBatchId).ToListAsync(cancellationToken);
        foreach (var batchId in pendingIds)
        {
            if (cancellationToken.IsCancellationRequested) return;
            var claim = await ClaimBatchAsync(batchId, cancellationToken);
            if (claim is null) continue;
            var (organizationId, actorId) = claim.Value;
            var itemIds = await db.MemberInvitationBatchItems.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.MemberInvitationBatchId == batchId &&
                    item.Status == "Pending")
                .OrderBy(item => item.Email).ThenBy(item => item.MemberId)
                .Select(item => item.MemberInvitationBatchItemId).ToListAsync(cancellationToken);
            foreach (var itemId in itemIds)
            {
                if (cancellationToken.IsCancellationRequested) return;
                await ProcessItemAsync(organizationId, actorId, itemId, cancellationToken);
            }
            await CompleteBatchAsync(batchId, cancellationToken);
        }
    }

    /// <summary>Markiert einen wartenden oder unterbrochenen Lauf transaktional als laufend und liefert Organisation und Auslöser.</summary>
    private async Task<(Guid OrganizationId, Guid ActorId)?> ClaimBatchAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var info = await db.MemberInvitationBatches.AsNoTracking().Where(item => item.MemberInvitationBatchId == batchId)
            .Select(item => new { item.OrganizationId, item.CreatedBy }).SingleOrDefaultAsync(cancellationToken);
        if (info is null) return null;
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, info.OrganizationId, cancellationToken);
        var batch = await db.MemberInvitationBatches.SingleOrDefaultAsync(item => item.MemberInvitationBatchId == batchId,
            cancellationToken);
        if (batch is null || batch.Status is not ("Queued" or "Running")) return null;
        batch.Status = "Running";
        batch.StartedAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (batch.OrganizationId, batch.CreatedBy);
    }

    /// <summary>Prüft einen einzelnen Empfänger erneut und versendet die Einladung, ohne andere Empfänger zu blockieren.</summary>
    private async Task ProcessItemAsync(Guid organizationId, Guid actorId, Guid itemId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var item = await db.MemberInvitationBatchItems.AsNoTracking()
            .SingleAsync(entry => entry.OrganizationId == organizationId &&
                entry.MemberInvitationBatchItemId == itemId, cancellationToken);
        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(entry =>
            entry.OrganizationId == organizationId && entry.MemberId == item.MemberId, cancellationToken);
        if (member is null)
        {
            await FinishItemAsync(itemId, "Skipped", "MemberDeleted", null, cancellationToken);
            return;
        }
        var evaluation = (await EvaluateAsync(organizationId, [member], cancellationToken)).Single();
        if (evaluation.Reason is not null)
        {
            await FinishItemAsync(itemId, "Skipped", evaluation.Reason, null, cancellationToken);
            return;
        }
        try
        {
            var invited = await access.InviteAsync(organizationId, actorId, item.MemberId, cancellationToken);
            if (!invited)
            {
                await FinishItemAsync(itemId, "Skipped", "MemberDeleted", null, cancellationToken);
                return;
            }
            await FinishItemAsync(itemId, "Sent", null, null, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is ArgumentException or DfbNetImportConflictException)
        {
            db.ChangeTracker.Clear();
            var current = await db.Members.AsNoTracking().SingleOrDefaultAsync(entry =>
                entry.OrganizationId == organizationId && entry.MemberId == item.MemberId, cancellationToken);
            if (current is null)
            {
                await FinishItemAsync(itemId, "Skipped", "MemberDeleted", null, cancellationToken);
                return;
            }
            var currentEvaluation = (await EvaluateAsync(organizationId, [current], cancellationToken)).Single();
            if (currentEvaluation.Reason is not null)
                await FinishItemAsync(itemId, "Skipped", currentEvaluation.Reason, null, cancellationToken);
            else
                await FinishItemAsync(itemId, "Failed", null, Truncate(exception.Message), cancellationToken);
        }
        catch (Exception exception) when (exception is SmtpException or SmtpConfigurationException or IOException or SocketException or TimeoutException or InvalidOperationException)
        {
            await FinishItemAsync(itemId, "Failed", null, Truncate(exception.Message), cancellationToken);
        }
    }

    /// <summary>Speichert Status, Grund, Fehlermeldung und Verarbeitungszeitpunkt eines einzelnen Empfängers.</summary>
    private async Task FinishItemAsync(Guid itemId, string status, string? reason, string? errorMessage,
        CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var item = await db.MemberInvitationBatchItems.SingleAsync(entry =>
            entry.MemberInvitationBatchItemId == itemId, cancellationToken);
        item.Status = status;
        item.Reason = reason;
        item.ErrorMessage = errorMessage;
        item.ProcessedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Schließt einen Lauf nach Verarbeitung aller wartenden Empfänger mit Endstatus und Protokolleintrag ab.</summary>
    private async Task CompleteBatchAsync(Guid batchId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var batch = await db.MemberInvitationBatches.SingleOrDefaultAsync(item => item.MemberInvitationBatchId == batchId,
            cancellationToken);
        if (batch is null) return;
        var statuses = await db.MemberInvitationBatchItems.AsNoTracking()
            .Where(item => item.MemberInvitationBatchId == batchId)
            .Select(item => item.Status).ToListAsync(cancellationToken);
        var sent = statuses.Count(status => status == "Sent");
        var failed = statuses.Count(status => status == "Failed");
        batch.Status = failed == 0 ? "Completed" : sent > 0 ? "PartiallyFailed" : "Failed";
        batch.CompletedAt = DateTimeOffset.UtcNow;
        AddBatchAudit(batch.OrganizationId, batch.CreatedBy, batch.MemberInvitationBatchId, "MemberInvitationBatchCompleted",
            $"Einladungslauf abgeschlossen: {sent} erfolgreich, {failed} fehlgeschlagen, {statuses.Count(status => status == "Skipped")} übersprungen.");
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Prüft die Auswahlangaben auf vollständige, eindeutige Kennungen und gültige Filterwerte.</summary>
    private static void ValidateSelection(
        MemberListQuery? filter, IReadOnlyList<Guid>? memberIds, bool selectAll, IReadOnlyList<Guid>? excludedMemberIds)
    {
        if (filter is null) throw new ArgumentException("Die Auswahl ist ungültig.");
        if (!selectAll && (memberIds is not { Count: > 0 } || memberIds.Distinct().Count() != memberIds.Count))
            throw new ArgumentException("Bitte wählen Sie gültige Mitglieder aus.");
        if (memberIds is { Count: > 0 } && memberIds.Distinct().Count() != memberIds.Count)
            throw new ArgumentException("Bitte wählen Sie gültige Mitglieder aus.");
        if (excludedMemberIds is not null && excludedMemberIds.Distinct().Count() != excludedMemberIds.Count)
            throw new ArgumentException("Die Ausschlüsse enthalten ungültige Kennungen.");
        if (filter.VisibleColumns is { Length: 0 } ||
            filter.VisibleColumns?.Any(field => !MembersController.AllowedColumns.Contains(field)) == true)
            throw new ArgumentException("Die sichtbaren Spalten sind ungültig.");
        if (!string.IsNullOrEmpty(filter.AccessStatus) && !MemberListFilter.AllowedAccessStatuses.Contains(filter.AccessStatus))
            throw new ArgumentException("Der Zugangsstatus ist ungültig.");
        if (!AnniversaryFilter.IsValidSelection(filter.AnniversaryYear, filter.AnniversaryBasis))
            throw new ArgumentException("Die Jubiläumsfilterung ist ungültig.");
    }

    /// <summary>Lehnt Auswahlen mit fremden oder gelöschten Gruppenkennungen ab.</summary>
    private async Task ValidateGroupAsync(Guid organizationId, MemberListQuery filter, CancellationToken cancellationToken)
    {
        if (filter.GroupId is { } groupId &&
            !await MemberListFilter.IsValidGroupAsync(db, organizationId, groupId, cancellationToken))
            throw new ArgumentException("Die gewählte Gruppe ist ungültig.");
    }

    /// <summary>Lehnt Auswahlen mit Ehrungskennungen ab, die nicht zum Katalog der Organisation gehören.</summary>
    private async Task ValidateHonorsAsync(Guid organizationId, MemberListQuery filter, CancellationToken cancellationToken)
    {
        if (filter.HonorIds is { Length: > 0 } honorIds &&
            !await MemberListFilter.AreValidHonorsAsync(db, organizationId, honorIds, cancellationToken))
            throw new ArgumentException("Die gewählten Ehrungen sind ungültig.");
    }

    /// <summary>Löst die bestätigte Auswahl serverseitig in Mitglieder der Organisation auf.</summary>
    private async Task<List<Member>> ResolveSelectionAsync(Guid organizationId, MemberListQuery filter,
        IReadOnlyList<Guid>? memberIds, bool selectAll, IReadOnlyList<Guid>? excludedMemberIds, CancellationToken cancellationToken)
    {
        if (selectAll)
            return await MemberListFilter.SelectAsync(db, organizationId, filter, memberIds, true, excludedMemberIds, cancellationToken);
        var matched = await MemberListFilter.SelectAsync(db, organizationId, filter, memberIds, false, null, cancellationToken);
        var ids = memberIds!.ToArray();
        var deleted = await db.Members.AsNoTracking()
            .Where(member => member.OrganizationId == organizationId && ids.Contains(member.MemberId) && member.IsDeleted)
            .ToListAsync(cancellationToken);
        return matched.Concat(deleted).OrderBy(member => member.MemberId).ToList();
    }

    /// <summary>Prüft jede Auswahl auf Empfängereignung und liefert den Grund für übersprungene Mitglieder.</summary>
    private async Task<List<Eligibility>> EvaluateAsync(
        Guid organizationId, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        var memberIds = members.Select(member => member.MemberId).Distinct().ToArray();
        var accounts = await db.MemberAccounts.AsNoTracking()
            .Where(account => account.OrganizationId == organizationId && memberIds.Contains(account.MemberId))
            .ToListAsync(cancellationToken);
        var accountsByMember = accounts.ToDictionary(account => account.MemberId);
        var normalizedEmails = members.Select(GetValidEmail).OfType<string>()
            .Select(email => email.ToUpperInvariant()).Distinct().ToArray();
        var accountsByEmail = normalizedEmails.Length == 0
            ? []
            : await db.MemberAccounts.AsNoTracking()
                .Where(account => normalizedEmails.Contains(account.NormalizedEmail))
                .Select(account => new { account.OrganizationId, account.MemberId, account.NormalizedEmail })
                .ToListAsync(cancellationToken);
        var emailCounts = members.Select(GetValidEmail).OfType<string>()
            .Select(email => email.ToUpperInvariant())
            .GroupBy(email => email).ToDictionary(group => group.Key, group => group.Count());
        var result = new List<Eligibility>();
        foreach (var member in members)
        {
            var email = GetValidEmail(member);
            accountsByMember.TryGetValue(member.MemberId, out var account);
            string? reason = null;
            if (member.IsDeleted) reason = "MemberDeleted";
            else if (member.Status != "Active") reason = "MemberInactive";
            else if (email is null) reason = "InvalidEmail";
            else
            {
                var normalized = email.ToUpperInvariant();
                if (emailCounts[normalized] > 1) reason = "DuplicateEmail";
                else if (accountsByEmail.Any(entry => entry.NormalizedEmail == normalized &&
                    (entry.OrganizationId != organizationId || entry.MemberId != member.MemberId)))
                    reason = "EmailConflict";
                else if (account?.IsBlocked == true) reason = "Blocked";
                else if (account?.VerifiedAt is not null) reason = "AlreadyActive";
            }
            result.Add(new Eligibility(member, email, reason));
        }
        return result;
    }

    /// <summary>Liefert die bereinigte E-Mail-Adresse eines Mitglieds oder null bei fehlender oder ungültiger Adresse.</summary>
    private static string? GetValidEmail(Member member)
    {
        var email = member.PrimaryEmail?.Trim() ?? "";
        if (email.Length == 0 || email.Length > 320) return null;
        return MailAddress.TryCreate(email, out var address) && address.Address == email ? email : null;
    }

    /// <summary>Stellt sicher, dass die effektive SMTP-Konfiguration für den Versand vollständig und sicher ist.</summary>
    private async Task EnsureSmtpConfiguredAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var settings = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        if (!settings.IsComplete())
            throw new SmtpConfigurationException("Die SMTP-Konfiguration ist unvollständig.");
        if (!Uri.TryCreate(settings.PublicBaseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new SmtpConfigurationException("Die SMTP-Konfiguration oder die öffentliche HTTPS-Adresse ist unvollständig.");
    }

    /// <summary>Prüft, ob für die Organisation bereits ein wartender oder laufender Einladungslauf besteht.</summary>
    private Task<bool> HasActiveBatchAsync(Guid organizationId, CancellationToken cancellationToken) =>
        db.MemberInvitationBatches.AnyAsync(item => item.OrganizationId == organizationId &&
            (item.Status == "Queued" || item.Status == "Running"), cancellationToken);

    /// <summary>Zählt die Statuswerte einer Laufmenge in die Antwortzähler.</summary>
    private static MemberInvitationBatchCountsResponse BuildCounts(IEnumerable<string> statuses)
    {
        var list = statuses.ToList();
        return new MemberInvitationBatchCountsResponse(list.Count, list.Count(status => status == "Pending"),
            list.Count(status => status == "Sent"), list.Count(status => status == "Failed"),
            list.Count(status => status == "Skipped"));
    }

    /// <summary>Erzeugt die Laufantwort aus gespeicherten Laufdaten und den zugehörigen Empfängern.</summary>
    private static MemberInvitationBatchResponse ToResponse(MemberInvitationBatch batch, IEnumerable<MemberInvitationBatchItem> items) =>
        ToResponse(batch, BuildCounts(items.Select(item => item.Status)));

    /// <summary>Erzeugt die Laufantwort aus gespeicherten Laufdaten und vorberechneten Zählern.</summary>
    private static MemberInvitationBatchResponse ToResponse(MemberInvitationBatch batch, MemberInvitationBatchCountsResponse counts) =>
        new(batch.MemberInvitationBatchId, batch.Status, batch.CreatedBy, batch.CreatedAt, batch.StartedAt,
            batch.CompletedAt, batch.RetryOfMemberInvitationBatchId, counts);

    /// <summary>Schreibt die Start- oder Abschlussmeldung eines Einladungslaufs ins Änderungsprotokoll.</summary>
    private void AddBatchAudit(Guid organizationId, Guid actorId, Guid batchId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            EntityType = "MemberInvitationBatch",
            EntityId = batchId,
            Action = action,
            ChangeSummary = summary,
            OccurredAt = DateTimeOffset.UtcNow
        });

    /// <summary>Begrenzt eine Fehlermeldung auf die im Protokoll und Ergebnis zulässige Länge.</summary>
    private static string Truncate(string message) => message.Length > 1000 ? message[..1000] : message;

    /// <summary>Hält Mitglied, ermittelte E-Mail-Adresse und optionalen Überspringungsgrund einer Prüfung fest.</summary>
    private sealed record Eligibility(Member Member, string? Email, string? Reason);
}
