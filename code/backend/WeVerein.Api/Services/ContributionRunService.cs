using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Bereitet Beitragsläufe vor, prüft Einzugsdaten und erzeugt SEPA-XML-Lastschriftdateien.</summary>
public sealed class ContributionRunService(
    WeVereinDbContext db,
    IContributionPreNotificationSender preNotificationSender,
    INotificationEmailService? notifications = null) : IContributionRunService
{
    private const string DraftStatus = "Draft";
    private const string ExportedStatus = "Exported";
    private const string CollectedStatus = "Collected";
    private const string OpenClaimStatus = "Open";
    private const string IncludedClaimStatus = "Included";
    private const string PaidClaimStatus = "Paid";
    private const string FailedClaimStatus = "Failed";

    /// <summary>Liefert die auswählbaren Abteilungen und den Hauptverein in stabiler Reihenfolge.</summary>
    public async Task<IReadOnlyList<ContributionRunGroupResponse>> ListGroupsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var groups = await db.Groups.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && !item.IsDeleted)
            .OrderByDescending(item => item.IsMainGroup).ThenBy(item => item.Name)
            .Select(item => new ContributionRunGroupResponse(item.GroupId, item.Name, item.IsMainGroup, item.IsActive))
            .ToListAsync(cancellationToken);
        var groupContributions = await db.ContributionGroups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.Scope == "Group")
            .Select(item => new { item.ContributionGroupId, item.GroupId })
            .ToListAsync(cancellationToken);
        var eligibleGroupIds = groupContributions
            .Where(item => item.GroupId is not null)
            .Select(item => item.GroupId!.Value)
            .ToHashSet();
        var contributionIds = groupContributions.Select(item => item.ContributionGroupId).ToHashSet();
        var legacyAssignments = await db.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && !item.IsDeleted &&
                           !item.IsMainGroup && item.ContributionGroupId != null)
            .Select(item => new { item.GroupId, item.ContributionGroupId })
            .ToListAsync(cancellationToken);
        foreach (var legacy in legacyAssignments)
        {
            if (legacy.ContributionGroupId is { } contributionGroupId &&
                contributionIds.Contains(contributionGroupId))
                eligibleGroupIds.Add(legacy.GroupId);
        }
        return groups.Where(group => group.IsMainGroup || eligibleGroupIds.Contains(group.GroupId)).ToList();
    }

    /// <summary>Liefert die Beitragsläufe einer Organisation in absteigender Jahres- und Zeitfolge.</summary>
    public async Task<IReadOnlyList<ContributionRunSummaryResponse>> ListAsync(
        Guid organizationId, int? year, CancellationToken cancellationToken)
    {
        var query = db.ContributionRuns.AsNoTracking().Where(run => run.OrganizationId == organizationId);
        if (year is not null) query = query.Where(run => run.ContributionYear == year.Value);
        var runs = await query.OrderByDescending(run => run.ContributionYear)
            .ThenByDescending(run => run.CreatedAt).ToListAsync(cancellationToken);
        var summaries = new List<ContributionRunSummaryResponse>(runs.Count);
        foreach (var run in runs)
        {
            var computation = await BuildComputationAsync(run, cancellationToken);
            var response = computation.Response;
            summaries.Add(new ContributionRunSummaryResponse(
                response.ContributionRunId, response.GroupId, response.GroupName, response.IsMainGroup,
                response.ContributionYear, response.GroupingMode, response.Status,
                response.PlannedCollectionDate, response.PreNotificationLeadDays, response.CreatedAt,
                response.TotalAmount, response.IncludedClaimCount, response.SkippedClaimCount,
                response.PaymentFile is not null, response.HintClaimCount));
        }
        return summaries;
    }

    /// <summary>Liefert einen einzelnen Beitragslauf mit vollständiger Vorschau und Dateistatus.</summary>
    public async Task<ContributionRunResponse?> GetAsync(
        Guid organizationId, Guid runId, CancellationToken cancellationToken)
    {
        var run = await db.ContributionRuns.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId, cancellationToken);
        if (run is null) return null;
        return (await BuildComputationAsync(run, cancellationToken)).Response;
    }

    /// <summary>Legt einen Beitragslauf an und erzeugt fehlende Beitragsforderungen des Kalenderjahres.</summary>
    public async Task<ContributionRunResponse> CreateAsync(
        Guid organizationId, Guid actorId, CreateContributionRunRequest request, CancellationToken cancellationToken)
    {
        if (request.GroupId is null || request.GroupId == Guid.Empty)
            throw new ArgumentException("Bitte wählen Sie eine Abteilung oder den Hauptverein aus.");
        if (request.ContributionYear is null or < 2000 or > 2200)
            throw new ArgumentException("Bitte wählen Sie ein gültiges Beitragsjahr.");
        if (request.GroupingMode is not ("PerPayer" or "PerClaim"))
            throw new ArgumentException("Bitte wählen Sie eine gültige Zusammenfassung für den Beitragslauf.");
        if (request.PreNotificationLeadDays is < 0 or > 365)
            throw new ArgumentException("Die Vorabfrist muss zwischen 0 und 365 Kalendertagen liegen.");
        var organization = await db.Organizations.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId, cancellationToken)
            ?? throw new InvalidOperationException("Die Organisation ist nicht verfügbar.");
        var runGroup = await LoadGroupForRequestAsync(organizationId, request.GroupId, cancellationToken);
        var today = TodayLocal(organization);
        if (request.PlannedCollectionDate is { } planned && planned < today)
            throw new ArgumentException("Das geplante Einzugsdatum darf nicht in der Vergangenheit liegen.");
        var leadDays = request.PreNotificationLeadDays ?? DefaultLeadDays(organization);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        await EnsureClaimsAsync(organizationId, runGroup, request.ContributionYear.Value, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var run = new ContributionRun
        {
            ContributionRunId = Guid.NewGuid(),
            OrganizationId = organizationId,
            GroupId = runGroup.GroupId,
            ContributionYear = request.ContributionYear.Value,
            GroupingMode = request.GroupingMode,
            Status = DraftStatus,
            PlannedCollectionDate = request.PlannedCollectionDate,
            PreNotificationLeadDays = leadDays,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.ContributionRuns.Add(run);
        Audit(organizationId, actorId, "ContributionRun", run.ContributionRunId, "ContributionRunPrepared",
            $"Beitragslauf {run.ContributionYear} für {runGroup.Name} vorbereitet.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildComputationAsync(run, cancellationToken)).Response;
    }

    /// <summary>Ändert die Einstellungen eines noch nicht exportierten Beitragslaufs und aktualisiert die Vorschau.</summary>
    public async Task<ContributionRunResponse?> UpdateAsync(
        Guid organizationId, Guid actorId, Guid runId, UpdateContributionRunRequest request,
        CancellationToken cancellationToken)
    {
        if (request.GroupingMode is not null and not ("PerPayer" or "PerClaim"))
            throw new ArgumentException("Bitte wählen Sie eine gültige Zusammenfassung für den Beitragslauf.");
        if (request.PreNotificationLeadDays is < 0 or > 365)
            throw new ArgumentException("Die Vorabfrist muss zwischen 0 und 365 Kalendertagen liegen.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.ContributionRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId, cancellationToken);
        if (run is null) return null;
        if (run.Status != DraftStatus)
            throw new InvalidOperationException("Ein bereits exportierter Beitragslauf kann nicht mehr geändert werden.");
        var organization = await db.Organizations.AsNoTracking().SingleAsync(item =>
            item.OrganizationId == organizationId, cancellationToken);
        if (request.PlannedCollectionDate is { } planned && planned < TodayLocal(organization))
            throw new ArgumentException("Das geplante Einzugsdatum darf nicht in der Vergangenheit liegen.");
        if (request.GroupId is not null)
        {
            var changedGroup = await LoadGroupForRequestAsync(organizationId, request.GroupId, cancellationToken);
            run.GroupId = changedGroup.GroupId;
        }
        else if (run.GroupId is null)
        {
            throw new InvalidOperationException("Dem Beitragslauf ist keine Abteilung und kein Hauptverein zugeordnet.");
        }
        if (request.GroupingMode is not null) run.GroupingMode = request.GroupingMode;
        if (request.PlannedCollectionDate is not null) run.PlannedCollectionDate = request.PlannedCollectionDate;
        else if (request.PlannedCollectionDate is null && request.GroupId is null &&
                 request.GroupingMode is null && request.PreNotificationLeadDays is null)
            throw new ArgumentException("Bitte geben Sie mindestens eine zu ändernde Einstellung an.");
        if (request.PreNotificationLeadDays is not null) run.PreNotificationLeadDays = request.PreNotificationLeadDays.Value;
        var runGroup = await LoadRunGroupAsync(run, cancellationToken);
        await EnsureClaimsAsync(organizationId, runGroup, run.ContributionYear, cancellationToken);
        run.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(organizationId, actorId, "ContributionRun", run.ContributionRunId, "ContributionRunUpdated",
            $"Beitragslauf {run.ContributionYear} für {runGroup.Name} aktualisiert.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildComputationAsync(run, cancellationToken)).Response;
    }

    /// <summary>Löscht einen vorbereiteten Beitragslauf samt Vorabinformationsprotokoll und den zugehörigen offenen Forderungen.</summary>
    public async Task<bool> DeleteAsync(
        Guid organizationId, Guid actorId, Guid runId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.ContributionRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId, cancellationToken);
        if (run is null) return false;
        if (run.Status != DraftStatus)
            throw new InvalidOperationException("Nur Beitragsläufe im Status „Vorbereitet“ können gelöscht werden.");
        var notifications = await db.ContributionRunPreNotifications.Where(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId).ToListAsync(cancellationToken);
        if (notifications.Count > 0)
        {
            db.ContributionRunPreNotifications.RemoveRange(notifications);
            await db.SaveChangesAsync(cancellationToken);
        }
        var removedClaims = 0;
        var anotherDraftExists = await db.ContributionRuns.AnyAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId != runId &&
            item.GroupId == run.GroupId && item.ContributionYear == run.ContributionYear &&
            item.Status == DraftStatus, cancellationToken);
        if (!anotherDraftExists && run.GroupId is not null)
        {
            var openClaims = await db.ContributionClaims.Where(item =>
                    item.OrganizationId == organizationId && item.GroupId == run.GroupId &&
                    item.ContributionYear == run.ContributionYear && item.ContributionRunId == null &&
                    item.Status == OpenClaimStatus && !item.RequiresApproval)
                .ToListAsync(cancellationToken);
            var claimIds = openClaims.Select(item => item.ContributionClaimId).ToArray();
            var claimedEventIds = claimIds.Length == 0
                ? []
                : await db.ContributionClaimEvents.Where(item =>
                        item.OrganizationId == organizationId && claimIds.Contains(item.ContributionClaimId))
                    .Select(item => item.ContributionClaimId).Distinct().ToListAsync(cancellationToken);
            var deletableClaims = openClaims.Where(item => !claimedEventIds.Contains(item.ContributionClaimId)).ToArray();
            if (deletableClaims.Length > 0)
            {
                db.ContributionClaims.RemoveRange(deletableClaims);
                removedClaims = deletableClaims.Length;
            }
        }
        db.ContributionRuns.Remove(run);
        Audit(organizationId, actorId, "ContributionRun", runId, "ContributionRunDeleted",
            $"Beitragslauf {run.ContributionYear} gelöscht; {removedClaims} offene Beitragsforderungen entfernt.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Versendet die optionale Vorabinformation an alle Mitglieder mit E-Mail-Adresse und protokolliert den Versand.</summary>
    public async Task<ContributionRunResponse?> SendPreNotificationsAsync(
        Guid organizationId, Guid actorId, Guid runId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.ContributionRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId, cancellationToken);
        if (run is null) return null;
        if (run.Status != DraftStatus)
            throw new InvalidOperationException("Die Vorabinformation kann nur für einen vorbereiteten Beitragslauf versendet werden.");
        var runGroup = await LoadRunGroupAsync(run, cancellationToken);
        await EnsureClaimsAsync(organizationId, runGroup, run.ContributionYear, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        var computation = await BuildComputationAsync(run, cancellationToken);
        if (computation.Response.Claims.Count == 0)
            throw new InvalidOperationException("Es sind keine Beitragsforderungen für die Vorabinformation vorhanden.");
        var allClaimIds = computation.Response.Claims.Select(item => item.ContributionClaimId).ToArray();
        var exemptClaimIds = allClaimIds.Length == 0
            ? new HashSet<Guid>()
            : (await db.ContributionClaims.AsNoTracking().Where(item =>
                    item.OrganizationId == organizationId && allClaimIds.Contains(item.ContributionClaimId) &&
                    item.FeeExemptionHonorId != null)
                .Select(item => item.ContributionClaimId).ToListAsync(cancellationToken)).ToHashSet();
        var notifiableClaims = computation.Response.Claims
            .Where(item => !exemptClaimIds.Contains(item.ContributionClaimId)).ToArray();
        if (notifiableClaims.Length == 0)
            throw new InvalidOperationException("Es sind keine Beitragsforderungen für die Vorabinformation vorhanden.");
        var claimMemberIds = notifiableClaims.SelectMany(item =>
            new[] { item.MemberId, item.PayerMemberId ?? Guid.Empty }).Where(id => id != Guid.Empty).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && claimMemberIds.Contains(item.MemberId))
            .ToListAsync(cancellationToken);
        var memberMap = members.ToDictionary(item => item.MemberId);
        var externalIds = notifiableClaims.Where(item => item.ExternalPayerId is not null)
            .Select(item => item.ExternalPayerId!.Value).Distinct().ToArray();
        var externalPayers = await db.ExternalPayers.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && externalIds.Contains(item.ExternalPayerId))
            .ToListAsync(cancellationToken);
        var externalMap = externalPayers.ToDictionary(item => item.ExternalPayerId);
        var organizationName = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId).Select(item => item.Name)
            .SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var recipients = new Dictionary<string, NotificationRecipient>();
        foreach (var claim in notifiableClaims)
        {
            if (memberMap.TryGetValue(claim.MemberId, out var member))
                AddNotificationRecipient(recipients, claim.MemberId, null,
                    MemberName(member) ?? claim.MemberName, member.PrimaryEmail, claim);
            if (claim.PayerMemberId is { } payerMemberId && payerMemberId != claim.MemberId &&
                memberMap.TryGetValue(payerMemberId, out var payerMember))
                AddNotificationRecipient(recipients, payerMemberId, null,
                    MemberName(payerMember) ?? claim.PayerName, payerMember.PrimaryEmail, claim);
            if (claim.ExternalPayerId is { } externalPayerId &&
                externalMap.TryGetValue(externalPayerId, out var externalPayer))
                AddNotificationRecipient(recipients, null, externalPayerId,
                    externalPayer.Name, externalPayer.Email, claim);
        }
        if (recipients.Count == 0)
            throw new InvalidOperationException("Keine Mitglieder mit E-Mail-Adresse für die Vorabinformation vorhanden.");
        var existing = await db.ContributionRunPreNotifications.Where(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId).ToListAsync(cancellationToken);
        db.ContributionRunPreNotifications.RemoveRange(existing);
        var sentCount = 0;
        var failedCount = 0;
        foreach (var recipient in recipients.Values.OrderBy(item => item.Name).ThenBy(item => item.Key))
        {
            var amount = recipient.Claims.Sum(item => item.Amount);
            var claimLines = recipient.Claims
                .Select(item => $"{item.MemberName} – {item.ContributionGroupName}: {FormatAmount(item.Amount)} {item.Currency}")
                .ToArray();
            var planned = run.PlannedCollectionDate is { } date
                ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                : "noch nicht festgelegt";
            var defaultBody = new StringBuilder()
                .AppendLine($"Sehr geehrte Damen und Herren, für den Beitragslauf {run.ContributionYear} sind folgende Beiträge vorgesehen:")
                .AppendLine(string.Join(Environment.NewLine, claimLines))
                .AppendLine($"Gesamtsumme: {FormatAmount(amount)} {recipient.Claims[0].Currency}")
                .AppendLine($"Geplantes Einzugsdatum: {planned}")
                .AppendLine("Die Lastschrift wird von Ihrem hinterlegten Konto eingezogen.")
                .ToString();
            var defaultSubject = $"Vorabinformation zum Beitragslauf {run.ContributionYear}";
            var values = NotificationPlaceholderValues.Create(organizationName, recipient.Email);
            if (recipient.PayerMemberId is { } payerMemberId && memberMap.TryGetValue(payerMemberId, out var payerMember))
                NotificationPlaceholderValues.SetMember(values, payerMember);
            else
                NotificationPlaceholderValues.SetPerson(values, null, null, null, recipient.Email, displayName: recipient.Name);
            values["E-Mail"] = recipient.Email;
            values["Beitragsjahr"] = run.ContributionYear.ToString(CultureInfo.InvariantCulture);
            values["Positionen"] = string.Join(Environment.NewLine, claimLines);
            values["Gesamtsumme"] = $"{FormatAmount(amount)} {recipient.Claims[0].Currency}";
            values["Einzugsdatum"] = planned;
            var (subject, body) = notifications is null
                ? (defaultSubject, defaultBody)
                : await notifications.ResolveAsync(run.OrganizationId, "ContributionPreNotification", values,
                    defaultSubject, defaultBody, cancellationToken);
            string status;
            string? error = null;
            try
            {
                await preNotificationSender.SendAsync(run.OrganizationId, recipient.Email, subject, body, cancellationToken);
                status = "Sent";
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                status = "Failed";
                error = exception.Message.Length > 500 ? exception.Message[..500] : exception.Message;
            }
            if (status == "Sent") sentCount++; else failedCount++;
            db.ContributionRunPreNotifications.Add(new ContributionRunPreNotification
            {
                ContributionRunPreNotificationId = Guid.NewGuid(),
                OrganizationId = organizationId,
                ContributionRunId = runId,
                PayerMemberId = recipient.PayerMemberId,
                ExternalPayerId = recipient.ExternalPayerId,
                PayerName = recipient.Name,
                RecipientEmail = recipient.Email,
                Status = status,
                OccurredAt = DateTimeOffset.UtcNow,
                ErrorReason = error
            });
        }
        run.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(organizationId, actorId, "ContributionRun", runId, "ContributionRunPreNotificationsSent",
            $"Vorabinformationen versendet: {sentCount} erfolgreich, {failedCount} fehlgeschlagen.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildComputationAsync(run, cancellationToken)).Response;
    }

    /// <summary>Erzeugt nach Bestätigung die SEPA-XML-Datei unabhängig von einer optionalen Vorabinformation.</summary>
    public async Task<ContributionRunResponse?> ExportAsync(
        Guid organizationId, Guid actorId, Guid runId, ExportContributionRunRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.Confirmed)
            throw new ArgumentException("Die Erzeugung der Lastschriftdatei muss ausdrücklich bestätigt werden.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.ContributionRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId, cancellationToken);
        if (run is null) return null;
        if (run.Status != DraftStatus)
            throw new InvalidOperationException("Der Beitragslauf wurde bereits exportiert oder abgeschlossen.");
        var runGroup = await LoadRunGroupAsync(run, cancellationToken);
        await EnsureClaimsAsync(organizationId, runGroup, run.ContributionYear, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        var computation = await BuildComputationAsync(run, cancellationToken);
        if (run.PlannedCollectionDate is null)
            throw new InvalidOperationException("Für den Export ist ein geplantes Einzugsdatum erforderlich.");
        if (computation.Transactions.Count == 0)
            throw new InvalidOperationException("Es sind keine einziehbaren Beiträge vorhanden.");
        var organization = await db.Organizations.AsNoTracking().SingleAsync(item =>
            item.OrganizationId == organizationId, cancellationToken);
        var creditorError = ValidateCreditor(organization, out var creditor);
        if (creditorError is not null || creditor is null)
            throw new InvalidOperationException(creditorError ?? "Die SEPA-Gläubigerdaten sind unvollständig.");
        if (computation.Transactions.Any(item => item.Account is null ||
                string.IsNullOrWhiteSpace(item.MandateReference) || item.MandateGrantedAt is null))
            throw new InvalidOperationException("Einzahlungsdaten haben sich seit der Vorschau geändert. Bitte laden Sie den Beitragslauf neu.");
        var xml = BuildSepaXml(run, computation.Transactions, creditor);
        var now = DateTimeOffset.UtcNow;
        var paymentFile = new PaymentFile
        {
            PaymentFileId = Guid.NewGuid(),
            OrganizationId = organizationId,
            PaymentType = "DirectDebit",
            ContributionRunId = runId,
            TransactionCount = computation.Transactions.Count,
            TotalAmount = computation.Transactions.Sum(item => item.Amount),
            CreatedAt = now,
            Status = "Created",
            FileName = $"sep-lastschrift-{run.ContributionYear}-{runId.ToString("N")[..8]}.xml",
            FileData = xml
        };
        db.PaymentFiles.Add(paymentFile);
        var includedClaimIds = computation.Transactions.SelectMany(item => item.Claims)
            .Select(item => item.Claim.ContributionClaimId).Distinct().ToArray();
        var claims = await db.ContributionClaims.Where(item =>
            item.OrganizationId == organizationId && includedClaimIds.Contains(item.ContributionClaimId))
            .ToListAsync(cancellationToken);
        if (claims.Count != includedClaimIds.Length || claims.Any(item =>
                item.Status != OpenClaimStatus || item.RequiresApproval))
            throw new InvalidOperationException("Eine Beitragsforderung hat sich inzwischen geändert. Bitte laden Sie den Beitragslauf neu.");
        foreach (var claim in claims)
        {
            claim.Status = IncludedClaimStatus;
            claim.ContributionRunId = runId;
        }
        run.Status = ExportedStatus;
        run.UpdatedAt = now;
        Audit(organizationId, actorId, "ContributionRun", runId, "ContributionRunExported",
            $"Beitragslauf {run.ContributionYear} als SEPA-Lastschriftdatei mit {paymentFile.TransactionCount} Transaktionen erstellt.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildComputationAsync(run, cancellationToken)).Response;
    }

    /// <summary>Bestätigt den manuellen Einzug und markiert die enthaltenen Forderungen als bezahlt.</summary>
    public async Task<ContributionRunResponse?> ConfirmCollectionAsync(
        Guid organizationId, Guid actorId, Guid runId, ConfirmContributionRunCollectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.Confirmed)
            throw new ArgumentException("Der erfolgreiche Einzug muss ausdrücklich bestätigt werden.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.ContributionRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId, cancellationToken);
        if (run is null) return null;
        if (run.Status == CollectedStatus)
            throw new InvalidOperationException("Der Einzug dieses Beitragslaufs wurde bereits bestätigt.");
        if (run.Status != ExportedStatus)
            throw new InvalidOperationException("Der Beitragslauf wurde noch nicht exportiert.");
        var now = DateTimeOffset.UtcNow;
        var claims = await db.ContributionClaims.Where(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId &&
            item.Status == IncludedClaimStatus).ToListAsync(cancellationToken);
        foreach (var claim in claims)
        {
            claim.Status = PaidClaimStatus;
            claim.PaidAt = now;
            db.ContributionClaimEvents.Add(new ContributionClaimEvent
            {
                ContributionClaimEventId = Guid.NewGuid(),
                OrganizationId = organizationId,
                ContributionClaimId = claim.ContributionClaimId,
                ContributionRunId = runId,
                Kind = "Charge",
                Amount = claim.Amount,
                Currency = claim.Currency,
                OccurredAt = now
            });
        }
        run.Status = CollectedStatus;
        run.UpdatedAt = now;
        Audit(organizationId, actorId, "ContributionRun", runId, "ContributionRunCollectionConfirmed",
            $"Erfolgreicher Einzug für Beitragslauf {run.ContributionYear} mit {claims.Count} Forderungen bestätigt.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildComputationAsync(run, cancellationToken)).Response;
    }

    /// <summary>Öffnet eine beanstandete Forderung und verlangt vor einem erneuten Einzug eine Freigabe.</summary>
    public async Task<ContributionRunResponse?> ReturnClaimAsync(
        Guid organizationId, Guid actorId, Guid runId, Guid claimId, ReturnContributionClaimRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            throw new ArgumentException("Für die Rückgabe ist ein Grund mit höchstens 500 Zeichen erforderlich.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.ContributionRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionRunId == runId, cancellationToken);
        if (run is null) return null;
        var claim = await db.ContributionClaims.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionClaimId == claimId &&
            item.ContributionRunId == runId, cancellationToken);
        if (claim is null) return null;
        if (claim.Status is not (IncludedClaimStatus or PaidClaimStatus))
            throw new InvalidOperationException("Nur eine enthaltene oder eingezogene Forderung kann zurückgegeben werden.");
        var now = DateTimeOffset.UtcNow;
        claim.Status = FailedClaimStatus;
        claim.RequiresApproval = true;
        claim.FailureReason = request.Reason.Trim();
        claim.ReturnedAt = now;
        run.UpdatedAt = now;
        db.ContributionClaimEvents.Add(new ContributionClaimEvent
        {
            ContributionClaimEventId = Guid.NewGuid(),
            OrganizationId = organizationId,
            ContributionClaimId = claimId,
            ContributionRunId = runId,
            Kind = "Return",
            Amount = claim.Amount,
            Currency = claim.Currency,
            OccurredAt = now,
            Reason = claim.FailureReason
        });
        Audit(organizationId, actorId, "ContributionClaim", claimId, "ContributionClaimReturned",
            $"Rückgabe gemeldet: {claim.FailureReason}");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildComputationAsync(run, cancellationToken)).Response;
    }

    /// <summary>Erteilt einem fehlgeschlagenen Einzug die ausdrückliche Freigabe für einen neuen Lauf.</summary>
    public async Task<bool> ApproveRetryAsync(
        Guid organizationId, Guid actorId, Guid claimId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var claim = await db.ContributionClaims.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.ContributionClaimId == claimId, cancellationToken);
        if (claim is null) return false;
        if (claim.Status != FailedClaimStatus && !claim.RequiresApproval)
            throw new InvalidOperationException("Die Forderung wartet nicht auf eine Freigabe.");
        claim.Status = OpenClaimStatus;
        claim.RequiresApproval = false;
        claim.FailureReason = null;
        claim.ReturnedAt = null;
        claim.PaidAt = null;
        claim.ContributionRunId = null;
        Audit(organizationId, actorId, "ContributionClaim", claimId, "ContributionClaimRetryApproved",
            "Erneuter Einzug nach Prüfung ausdrücklich freigegeben.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Liest die gespeicherte Lastschriftdatei für den geschützten Download.</summary>
    public async Task<PaymentFileContent?> GetPaymentFileAsync(
        Guid organizationId, Guid paymentFileId, CancellationToken cancellationToken)
    {
        var file = await db.PaymentFiles.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.PaymentFileId == paymentFileId, cancellationToken);
        return file is null
            ? null
            : new PaymentFileContent(file.FileName, "application/xml; charset=utf-8", file.FileData);
    }

    /// <summary>Erzeugt alle fehlenden Jahresforderungen für die Beitragszuordnungen der gewählten Gruppe.</summary>
    private async Task EnsureClaimsAsync(
        Guid organizationId, Group selectedGroup, int year, CancellationToken cancellationToken)
    {
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = new DateOnly(year, 12, 31);
        var allAssignments = await db.ContributionGroupAssignments.Where(item =>
                item.OrganizationId == organizationId && item.ValidFrom <= yearEnd &&
                (item.ValidUntil == null || item.ValidUntil >= yearStart))
            .OrderBy(item => item.ValidFrom).ToListAsync(cancellationToken);
        List<ContributionGroupAssignment> assignments;
        if (selectedGroup.IsMainGroup)
        {
            var mainContributionIds = await db.ContributionGroups.AsNoTracking().Where(item =>
                    item.OrganizationId == organizationId && item.Scope == "Main")
                .Select(item => item.ContributionGroupId).ToListAsync(cancellationToken);
            assignments = allAssignments.Where(item => item.GroupId == selectedGroup.GroupId ||
                    (item.GroupId == null && mainContributionIds.Contains(item.ContributionGroupId))).ToList();
        }
        else
        {
            assignments = allAssignments.Where(item => item.GroupId == selectedGroup.GroupId).ToList();
        }
        if (assignments.Count == 0) return;
        var latestAssignments = assignments
            .GroupBy(item => (item.MemberId, item.ContributionGroupId))
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.ValidFrom).Last());
        var memberIds = latestAssignments.Keys.Select(key => key.MemberId).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && memberIds.Contains(item.MemberId))
            .ToDictionaryAsync(item => item.MemberId, cancellationToken);
        var groupIds = latestAssignments.Keys.Select(key => key.ContributionGroupId).Distinct().ToArray();
        var groups = await db.ContributionGroups.AsNoTracking().Include(item => item.AgeTiers)
            .Where(item => item.OrganizationId == organizationId && groupIds.Contains(item.ContributionGroupId))
            .ToDictionaryAsync(item => item.ContributionGroupId, cancellationToken);
        var payerAssignments = await db.ContributionPayerAssignments.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && memberIds.Contains(item.MemberId))
            .ToDictionaryAsync(item => item.MemberId, cancellationToken);
        var memberHonors = await LoadMemberHonorsAsync(organizationId, memberIds, cancellationToken);
        var existingClaims = await db.ContributionClaims.Where(item =>
                item.OrganizationId == organizationId && item.ContributionYear == year &&
                item.GroupId == selectedGroup.GroupId)
            .ToListAsync(cancellationToken);
        var claimMap = existingClaims.ToDictionary(item => (item.MemberId, item.ContributionGroupId));
        foreach (var ((memberId, groupId), assignment) in latestAssignments)
        {
            if (!members.TryGetValue(memberId, out var member) || member.IsDeleted) continue;
            if (!groups.TryGetValue(groupId, out var group)) continue;
            payerAssignments.TryGetValue(memberId, out var payerAssignment);
            var payerMemberId = payerAssignment?.PayerMemberId ??
                (payerAssignment?.ExternalPayerId is null ? memberId : null);
            var externalPayerId = payerAssignment?.ExternalPayerId;
            var (tier, _) = ResolveAgeTier(group, member.BirthDate, year);
            memberHonors.TryGetValue(memberId, out var assignedHonors);
            var exemptionHonor = ResolveFeeExemptionHonor(assignedHonors ?? [], group.Scope);
            if (claimMap.TryGetValue((memberId, groupId), out var existing))
            {
                if (existing.Status == OpenClaimStatus && !existing.RequiresApproval)
                {
                    existing.PayerMemberId = payerMemberId;
                    existing.ExternalPayerId = externalPayerId;
                    existing.Amount = exemptionHonor is null
                        ? ResolveClaimAmount(assignment, group, tier, year)
                        : 0m;
                    existing.FeeExemptionHonorId = exemptionHonor?.HonorId;
                }
                continue;
            }
            var amount = exemptionHonor is null
                ? ResolveClaimAmount(assignment, group, tier, year)
                : 0m;
            var claim = new ContributionClaim
            {
                ContributionClaimId = Guid.NewGuid(),
                OrganizationId = organizationId,
                GroupId = selectedGroup.GroupId,
                MemberId = memberId,
                ContributionGroupId = groupId,
                ContributionYear = year,
                PayerMemberId = payerMemberId,
                ExternalPayerId = externalPayerId,
                Amount = amount,
                Currency = group.Currency,
                Status = OpenClaimStatus,
                RequiresApproval = false,
                ContributionAgeTierId = tier?.ContributionAgeTierId,
                FeeExemptionHonorId = exemptionHonor?.HonorId
            };
            db.ContributionClaims.Add(claim);
            claimMap[(memberId, groupId)] = claim;
        }
    }

    /// <summary>Lädt die einem Mitglied zugeordneten Ehrungen samt Katalogwerten für die Beitragsbefreiung.</summary>
    private async Task<Dictionary<Guid, List<Honor>>> LoadMemberHonorsAsync(
        Guid organizationId, IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        if (memberIds.Count == 0) return [];
        var assignments = await db.MemberHonors.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && memberIds.Contains(item.MemberId))
            .ToListAsync(cancellationToken);
        var honorIds = assignments.Select(item => item.HonorId).Distinct().ToArray();
        if (honorIds.Length == 0) return [];
        var honors = await db.Honors.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && honorIds.Contains(item.HonorId))
            .ToDictionaryAsync(item => item.HonorId, cancellationToken);
        return assignments.GroupBy(item => item.MemberId).ToDictionary(
            group => group.Key,
            group => group.Select(item => honors.GetValueOrDefault(item.HonorId))
                .Where(item => item is not null).Select(item => item!).ToList());
    }

    /// <summary>Ermittelt eine wirksame beitragsbefreiende Ehrung für den Geltungsbereich der Beitragsgruppe.</summary>
    private static Honor? ResolveFeeExemptionHonor(IReadOnlyList<Honor> honors, string groupScope) =>
        honors.Where(item =>
                item.FeeExemptionScope == "All" ||
                (item.FeeExemptionScope == "Main" && groupScope == "Main"))
            .OrderBy(item => item.FeeExemptionScope == "All" ? 0 : 1)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.HonorId)
            .FirstOrDefault();

    /// <summary>Ermittelt den Beitragsbetrag aus der aktuellen Beitragsgruppe, Altersstufe und Eintrittsregel.</summary>
    private static decimal ResolveClaimAmount(
        ContributionGroupAssignment assignment, ContributionGroup group, ContributionAgeTier? tier, int year)
    {
        if (group.AnnualAmount is null && group.AgeTiers.Count == 0) return 0m;
        decimal baseAmount;
        if (group.AgeTiers.Count > 0)
        {
            if (tier is null) return 0m;
            baseAmount = tier.AnnualAmount;
        }
        else
        {
            // Maßgeblich ist immer der aktuell in der Beitragsgruppe erfasste Jahresbetrag;
            // eine spätere Änderung der Beitragsdefinition wirkt sich beim nächsten Lauf aus.
            baseAmount = group.AnnualAmount ?? 0m;
        }
        var amount = assignment.IsChange || assignment.ValidFrom.Year != year
            ? baseAmount
            : ContributionService.FirstYearAmount(baseAmount, assignment.EntryRuleAtAssignment, assignment.ValidFrom);
        return decimal.Round(Math.Max(0m, amount), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Wählt die Altersstufe anhand des am 1. Januar vollendeten Lebensalters.</summary>
    private static (ContributionAgeTier? Tier, string? Error) ResolveAgeTier(
        ContributionGroup group, DateOnly? birthDate, int year)
    {
        if (group.AgeTiers.Count == 0) return (null, null);
        if (birthDate is null) return (null, "Geburtsdatum fehlt für Altersstaffel.");
        var age = ContributionService.AgeOnJanuaryFirst(birthDate.Value, year);
        var tier = group.AgeTiers.OrderBy(item => item.AgeFrom)
            .FirstOrDefault(item => item.AgeFrom <= age && (item.AgeTo is null || age <= item.AgeTo));
        return tier is null ? (null, "Keine passende Altersstufe.") : (tier, null);
    }

    /// <summary>Erstellt die Vorschau, Transaktionen und Exportblocker eines Beitragslaufs aus dem aktuellen Datenstand.</summary>
    private async Task<RunComputation> BuildComputationAsync(ContributionRun run, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().SingleAsync(item =>
            item.OrganizationId == run.OrganizationId, cancellationToken);
        var isDraft = run.Status == DraftStatus;
        var runGroup = run.GroupId is null ? null : await db.Groups.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == run.OrganizationId && item.GroupId == run.GroupId, cancellationToken);
        var runGroupName = runGroup?.Name ?? "Unbekannte Gruppe";
        var runIsMainGroup = runGroup?.IsMainGroup ?? false;
        var claimQuery = db.ContributionClaims.AsNoTracking().Where(item => item.OrganizationId == run.OrganizationId);
        if (isDraft)
        {
            claimQuery = run.GroupId is null
                ? claimQuery.Where(_ => false)
                : claimQuery.Where(item => item.ContributionYear == run.ContributionYear &&
                    item.GroupId == run.GroupId);
        }
        else
        {
            claimQuery = claimQuery.Where(item => item.ContributionRunId == run.ContributionRunId);
        }
        var claims = await claimQuery.ToListAsync(cancellationToken);
        var memberIds = claims.SelectMany(item => new[] { item.MemberId, item.PayerMemberId ?? Guid.Empty })
            .Where(id => id != Guid.Empty).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item =>
                item.OrganizationId == run.OrganizationId && memberIds.Contains(item.MemberId))
            .ToListAsync(cancellationToken);
        var memberMap = members.ToDictionary(item => item.MemberId);
        var externalIds = claims.Where(item => item.ExternalPayerId is not null)
            .Select(item => item.ExternalPayerId!.Value).Distinct().ToArray();
        var externalPayers = await db.ExternalPayers.AsNoTracking().Where(item =>
                item.OrganizationId == run.OrganizationId && externalIds.Contains(item.ExternalPayerId))
            .ToListAsync(cancellationToken);
        var externalMap = externalPayers.ToDictionary(item => item.ExternalPayerId);
        var groupIds = claims.Select(item => item.ContributionGroupId).Distinct().ToArray();
        var groups = await db.ContributionGroups.AsNoTracking().Include(item => item.AgeTiers)
            .Where(item => item.OrganizationId == run.OrganizationId &&
                           groupIds.Contains(item.ContributionGroupId))
            .ToListAsync(cancellationToken);
        var groupMap = groups.ToDictionary(item => item.ContributionGroupId);
        var feeExemptionHonorIds = claims.Where(item => item.FeeExemptionHonorId is not null)
            .Select(item => item.FeeExemptionHonorId!.Value).Distinct().ToArray();
        var feeExemptionHonors = feeExemptionHonorIds.Length == 0
            ? new Dictionary<Guid, Honor>()
            : await db.Honors.AsNoTracking().Where(item =>
                    item.OrganizationId == run.OrganizationId && feeExemptionHonorIds.Contains(item.HonorId))
                .ToDictionaryAsync(item => item.HonorId, cancellationToken);
        var accounts = await db.MemberBankAccounts.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId).ToListAsync(cancellationToken);
        var mandates = await db.DirectDebitMandates.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId).ToListAsync(cancellationToken);
        var preNotifications = await db.ContributionRunPreNotifications.AsNoTracking().Where(item =>
                item.OrganizationId == run.OrganizationId && item.ContributionRunId == run.ContributionRunId)
            .OrderBy(item => item.PayerName).ToListAsync(cancellationToken);
        var paymentFile = await db.PaymentFiles.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == run.OrganizationId && item.ContributionRunId == run.ContributionRunId,
            cancellationToken);
        var today = TodayLocal(organization);
        var plannedDate = run.PlannedCollectionDate ?? today;
        var evaluations = new List<ClaimEvaluation>(claims.Count);
        foreach (var claim in claims)
        {
            groupMap.TryGetValue(claim.ContributionGroupId, out var group);
            memberMap.TryGetValue(claim.MemberId, out var member);
            var payerMemberId = claim.PayerMemberId ??
                (claim.ExternalPayerId is null ? claim.MemberId : null);
            Member? payerMember = null;
            if (payerMemberId is not null) memberMap.TryGetValue(payerMemberId.Value, out payerMember);
            ExternalPayer? externalPayer = null;
            if (claim.ExternalPayerId is not null) externalMap.TryGetValue(claim.ExternalPayerId.Value, out externalPayer);
            var payerName = externalPayer is not null
                ? externalPayer.Name
                : MemberName(payerMember) ?? "Unbekannter Zahler";
            var payerEmail = externalPayer is not null ? externalPayer.Email : payerMember?.PrimaryEmail;
            string? skipReason = null;
            string? hint = null;
            DirectDebitMandate? mandate = null;
            MemberBankAccount? account = null;
            var feeExemptionHonor = claim.FeeExemptionHonorId is { } exemptionHonorId
                ? feeExemptionHonors.GetValueOrDefault(exemptionHonorId)
                : null;
            if (claim.FeeExemptionHonorId is not null)
            {
                hint = $"Beitragsfrei durch Ehrung: {feeExemptionHonor?.Name ?? "Unbekannte Ehrung"}";
            }
            else if (!isDraft)
            {
                var resolution = ResolveCollection(
                    payerMemberId, claim.ExternalPayerId, accounts, mandates, plannedDate, payerName);
                mandate = resolution.Mandate;
                account = resolution.Account;
            }
            else if (claim.Status == PaidClaimStatus)
            {
                skipReason = "Bereits eingezogen.";
            }
            else if (claim.Status == IncludedClaimStatus)
            {
                skipReason = "Bereits in einer Lastschriftdatei enthalten.";
            }
            else if (claim.Status == FailedClaimStatus || claim.RequiresApproval)
            {
                skipReason = "Fehlgeschlagener Einzug muss freigegeben werden.";
            }
            else if (member?.HasNoBankAccount == true || payerMember?.HasNoBankAccount == true)
            {
                skipReason = "Keine Bankverbindung.";
            }
            else if (group is null)
            {
                skipReason = "Kein Jahresbetrag hinterlegt.";
            }
            else if (group.AgeTiers.Count > 0 && ResolveAgeTier(group, member?.BirthDate, run.ContributionYear).Error is { } tierError)
            {
                skipReason = tierError;
            }
            else if (claim.Amount == 0)
            {
                hint = group.AnnualAmount is null && group.AgeTiers.Count == 0
                    ? "Kein Jahresbetrag hinterlegt; Betrag ist 0,00 €. Es wird keine Lastschrift erzeugt."
                    : "Betrag ist 0,00 €; es wird keine Lastschrift erzeugt.";
            }
            else if (claim.Amount < 0)
            {
                skipReason = "Kein positiver Beitragsbetrag.";
            }
            else
            {
                var resolution = ResolveCollection(
                    payerMemberId, claim.ExternalPayerId, accounts, mandates, plannedDate, payerName);
                if (resolution.Error is not null) skipReason = resolution.Error;
                else
                {
                    mandate = resolution.Mandate;
                    account = resolution.Account;
                }
            }
            evaluations.Add(new ClaimEvaluation(
                claim, member, group, payerMemberId, claim.ExternalPayerId, payerName, payerEmail,
                mandate, account, skipReason, hint,
                isDraft ? skipReason is null && hint is null : claim.FeeExemptionHonorId is null));
        }
        var transactions = BuildTransactions(evaluations, run.GroupingMode);
        var transactionResponses = transactions.Select(item => new ContributionRunTransactionResponse(
            item.PayerMemberId, item.ExternalPayerId, item.PayerName, item.MandateReference,
            MaskIban(item.Account?.Iban), item.Amount, item.Currency,
            item.Claims.Select(claim => new ContributionRunTransactionClaimResponse(
                claim.Claim.ContributionClaimId, claim.MemberName, claim.GroupName,
                claim.Claim.Amount, claim.Claim.Currency)).ToArray())).ToArray();
        var claimResponses = evaluations
            .OrderBy(item => item.PayerName).ThenBy(item => item.Claim.MemberId)
            .Select(item =>
            {
                ContributionAgeTierResponse? ageTier = null;
                if (item.Claim.ContributionAgeTierId is { } tierId && item.Group?.AgeTiers.FirstOrDefault(tier =>
                        tier.ContributionAgeTierId == tierId) is { } tier)
                    ageTier = new ContributionAgeTierResponse(tier.AgeFrom, tier.AgeTo, tier.AnnualAmount);
                return new ContributionRunClaimResponse(
                    item.Claim.ContributionClaimId, item.Claim.GroupId, item.Claim.MemberId,
                    MemberName(item.Member) ?? "Unbekanntes Mitglied",
                    item.Claim.ContributionGroupId, item.Group?.Name ?? "Unbekannte Beitragsgruppe",
                    item.Claim.ContributionYear, item.PayerMemberId, item.ExternalPayerId, item.PayerName,
                    item.Claim.Amount, item.Claim.Currency, item.Claim.Status, item.Claim.RequiresApproval,
                    ageTier, item.Included, item.SkipReason, item.Claim.FailureReason, item.Hint);
            }).ToArray();
        var preNotificationResponses = preNotifications.Select(item =>
            new ContributionRunPreNotificationResponse(
                item.ContributionRunPreNotificationId, item.PayerMemberId, item.ExternalPayerId,
                item.PayerName, item.RecipientEmail, item.Status, item.OccurredAt, item.ErrorReason)).ToArray();
        var paymentFileResponse = paymentFile is null ? null : new PaymentFileResponse(
            paymentFile.PaymentFileId, paymentFile.PaymentType, paymentFile.ContributionRunId,
            paymentFile.TransactionCount, paymentFile.TotalAmount, paymentFile.CreatedAt, paymentFile.Status);
        var includedEvaluations = evaluations.Where(item => item.Included).ToArray();
        var blockers = isDraft
            ? BuildExportBlockers(organization, run, transactions)
            : [];
        var hintClaimCount = evaluations.Count(item => item.Hint is not null);
        var response = new ContributionRunResponse(
            run.ContributionRunId, run.GroupId, runGroupName, runIsMainGroup,
            run.ContributionYear, run.GroupingMode, run.Status,
            run.PlannedCollectionDate, run.PreNotificationLeadDays, run.CreatedAt,
            includedEvaluations.Sum(item => item.Claim.Amount), includedEvaluations.Length,
            isDraft ? evaluations.Count(item => !item.Included && item.SkipReason is not null) : 0,
            claimResponses, transactionResponses, preNotificationResponses, blockers, paymentFileResponse,
            hintClaimCount);
        return new RunComputation(response, transactions, preNotifications);
    }

    /// <summary>Fasst geprüfte Forderungen je nach Modus zu einer oder mehreren Lastschriften zusammen.</summary>
    private static List<ResolvedTransaction> BuildTransactions(
        IReadOnlyList<ClaimEvaluation> evaluations, string groupingMode)
    {
        var included = evaluations.Where(item => item.Included).ToList();
        if (groupingMode == "PerClaim")
        {
            return included.Select(item => new ResolvedTransaction
            {
                PayerMemberId = item.PayerMemberId,
                ExternalPayerId = item.ExternalPayerId,
                PayerName = item.PayerName,
                PayerEmail = item.PayerEmail,
                MandateReference = item.Mandate?.MandateReference ?? string.Empty,
                MandateGrantedAt = item.Mandate?.GrantedAt,
                Account = item.Account,
                AccountHolder = string.IsNullOrWhiteSpace(item.Account?.AccountHolder)
                    ? item.PayerName : item.Account.AccountHolder,
                Amount = item.Claim.Amount,
                Currency = item.Claim.Currency,
                Claims =
                [
                    new ResolvedTransactionClaim(item.Claim, MemberName(item.Member) ?? "Unbekanntes Mitglied",
                        item.Group?.Name ?? "Unbekannte Beitragsgruppe")
                ]
            }).OrderBy(item => item.PayerName).ThenBy(item => item.Claims[0].Claim.ContributionClaimId).ToList();
        }
        return included
            .GroupBy(item => $"{PayerKey(item.PayerMemberId, item.ExternalPayerId)}:{item.Claim.Currency}")
            .Select(group =>
            {
                var first = group.First();
                return new ResolvedTransaction
                {
                    PayerMemberId = first.PayerMemberId,
                    ExternalPayerId = first.ExternalPayerId,
                    PayerName = first.PayerName,
                    PayerEmail = first.PayerEmail,
                    MandateReference = first.Mandate?.MandateReference ?? string.Empty,
                    MandateGrantedAt = first.Mandate?.GrantedAt,
                    Account = first.Account,
                    AccountHolder = string.IsNullOrWhiteSpace(first.Account?.AccountHolder)
                        ? first.PayerName : first.Account.AccountHolder,
                    Amount = group.Sum(item => item.Claim.Amount),
                    Currency = first.Claim.Currency,
                    Claims = group.Select(item => new ResolvedTransactionClaim(
                        item.Claim, MemberName(item.Member) ?? "Unbekanntes Mitglied",
                        item.Group?.Name ?? "Unbekannte Beitragsgruppe")).ToList()
                };
            })
            .OrderBy(item => item.PayerName).ThenBy(item => PayerKey(item.PayerMemberId, item.ExternalPayerId))
            .ToList();
    }

    /// <summary>Prüft Mandat und Bankverbindung eines Zahlers und liefert die verwendbaren Einzugsdaten.</summary>
    private static CollectionResolution ResolveCollection(
        Guid? payerMemberId, Guid? externalPayerId,
        IReadOnlyList<MemberBankAccount> accounts, IReadOnlyList<DirectDebitMandate> mandates,
        DateOnly plannedDate, string payerName)
    {
        var matchingMandates = mandates.Where(item =>
            (externalPayerId is not null && item.ExternalPayerId == externalPayerId && item.PayerMemberId is null) ||
            (externalPayerId is null && payerMemberId is not null && item.PayerMemberId == payerMemberId &&
             item.ExternalPayerId is null)).ToList();
        var matchingAccounts = accounts.Where(item =>
            (externalPayerId is not null && item.ExternalPayerId == externalPayerId && item.PayerMemberId is null) ||
            (externalPayerId is null && payerMemberId is not null && item.PayerMemberId == payerMemberId &&
             item.ExternalPayerId is null)).ToList();
        string? firstError = null;
        foreach (var mandate in matchingMandates.OrderBy(item => item.DirectDebitMandateId))
        {
            if (mandate.Status != "Active")
            {
                firstError ??= "Mandat ist nicht aktiv.";
                continue;
            }
            if (mandate.RequiresReview)
            {
                firstError ??= "Mandat muss geprüft werden.";
                continue;
            }
            if (mandate.GrantedAt is null)
            {
                firstError ??= "Mandatsdatum fehlt.";
                continue;
            }
            if (mandate.ValidFrom is { } validFrom && plannedDate < validFrom)
            {
                firstError ??= $"Mandat gilt erst ab {validFrom:dd.MM.yyyy}.";
                continue;
            }
            if (string.IsNullOrWhiteSpace(mandate.MandateReference))
            {
                firstError ??= "Mandatsreferenz fehlt.";
                continue;
            }
            if (mandate.MandateReference.Length > 35)
            {
                firstError ??= "Mandatsreferenz ist zu lang.";
                continue;
            }
            MemberBankAccount? account;
            if (mandate.MemberBankAccountId is { } accountId)
            {
                account = matchingAccounts.FirstOrDefault(item => item.MemberBankAccountId == accountId);
            }
            else
            {
                account = matchingAccounts.FirstOrDefault(item => HasUsableIban(item));
            }
            if (account is null || !HasUsableIban(account))
            {
                firstError ??= "Keine verwendbare Bankverbindung.";
                continue;
            }
            return new CollectionResolution(mandate, account, null);
        }
        if (matchingMandates.Count == 0) return new CollectionResolution(null, null, "Kein gültiges Mandat.");
        if (matchingMandates.All(item => item.Status == "Active" && !item.RequiresReview &&
                item.GrantedAt is not null && item.MandateReference.Length is > 0 and <= 35) &&
            matchingAccounts.All(item => !HasUsableIban(item)))
            return new CollectionResolution(null, null, "Keine verwendbare Bankverbindung.");
        return new CollectionResolution(null, null, firstError ?? "Kein gültiges Mandat.");
    }

    /// <summary>Prüft, ob eine Bankverbindung eine gültige IBAN besitzt.</summary>
    private static bool HasUsableIban(MemberBankAccount account)
    {
        if (string.IsNullOrWhiteSpace(account.Iban)) return false;
        var normalized = string.Concat(account.Iban.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
        return DfbNetPaymentImporter.IsValidIban(normalized);
    }

    /// <summary>Berechnet die Voraussetzungen, die vor dem Erzeugen der Lastschriftdatei erfüllt sein müssen.</summary>
    private static List<string> BuildExportBlockers(
        Organization organization, ContributionRun run,
        IReadOnlyList<ResolvedTransaction> transactions)
    {
        var blockers = new List<string>();
        if (run.PlannedCollectionDate is null)
            blockers.Add("Geplantes Einzugsdatum fehlt.");
        if (transactions.Count == 0)
            blockers.Add("Keine einziehbaren Beiträge vorhanden.");
        var creditorError = ValidateCreditor(organization, out _);
        if (creditorError is not null) blockers.Add(creditorError);
        return blockers;
    }

    /// <summary>Merkt einen Empfänger mit E-Mail-Adresse und seine Beitragsforderungen für die Vorabinformation.</summary>
    private static void AddNotificationRecipient(
        Dictionary<string, NotificationRecipient> recipients,
        Guid? payerMemberId,
        Guid? externalPayerId,
        string name,
        string? email,
        ContributionRunClaimResponse claim)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        var key = PayerKey(payerMemberId, externalPayerId);
        if (!recipients.TryGetValue(key, out var recipient))
        {
            recipient = new NotificationRecipient
            {
                Key = key,
                PayerMemberId = payerMemberId,
                ExternalPayerId = externalPayerId,
                Name = name,
                Email = email.Trim()
            };
            recipients[key] = recipient;
        }
        if (recipient.Claims.All(item => item.ContributionClaimId != claim.ContributionClaimId))
            recipient.Claims.Add(claim);
    }

    /// <summary>Validiert die für einen Beitragslauf ausgewählte Gruppe und liefert sie zurück.</summary>
    private async Task<Group> LoadGroupForRequestAsync(
        Guid organizationId, Guid? groupId, CancellationToken cancellationToken)
    {
        if (groupId is null || groupId == Guid.Empty)
            throw new ArgumentException("Bitte wählen Sie eine Abteilung oder den Hauptverein aus.");
        return await db.Groups.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.GroupId == groupId && !item.IsDeleted,
                cancellationToken)
            ?? throw new ArgumentException("Die gewählte Gruppe ist für den Verein nicht verfügbar.");
    }

    /// <summary>Lädt die einem bestehenden Beitragslauf zugeordnete Gruppe oder meldet einen ungültigen Zustand.</summary>
    private async Task<Group> LoadRunGroupAsync(ContributionRun run, CancellationToken cancellationToken) =>
        await db.Groups.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == run.OrganizationId && item.GroupId == run.GroupId && !item.IsDeleted,
            cancellationToken)
        ?? throw new InvalidOperationException("Die Gruppe des Beitragslaufs ist nicht verfügbar.");

    /// <summary>Prüft die für SEPA benötigten Gläubigerangaben aus den Organisationseinstellungen.</summary>
    private static string? ValidateCreditor(Organization organization, out SepaCreditor? creditor)
    {
        creditor = null;
        var settings = ReadSettings(organization);
        var creditorId = SettingString(settings, "sepaCreditorIdentifier");
        if (creditorId is null)
            return "Gläubiger-ID in den Systemeinstellungen fehlt.";
        creditorId = string.Concat(creditorId.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
        if (creditorId.Length is < 1 or > 35)
            return "Gläubiger-ID in den Systemeinstellungen ist ungültig.";
        var creditorIban = SettingString(settings, "sepaCreditorIban");
        if (creditorIban is null)
            return "Gläubiger-IBAN in den Systemeinstellungen fehlt.";
        creditorIban = string.Concat(creditorIban.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
        if (!DfbNetPaymentImporter.IsValidIban(creditorIban))
            return "Gläubiger-IBAN in den Systemeinstellungen ist ungültig.";
        var creditorName = SettingString(settings, "sepaCreditorName") ?? organization.Name;
        if (string.IsNullOrWhiteSpace(creditorName))
            return "Gläubigername fehlt.";
        var creditorBic = SettingString(settings, "sepaCreditorBic")?.ToUpperInvariant();
        if (creditorBic is not null && (creditorBic.Length is not (8 or 11) ||
            creditorBic.Take(6).Any(character => character is < 'A' or > 'Z') ||
            creditorBic.Skip(6).Any(character => !char.IsAsciiLetterOrDigit(character))))
            return "Gläubiger-BIC in den Systemeinstellungen ist ungültig.";
        creditor = new SepaCreditor(creditorId, creditorIban, creditorName.Trim(), creditorBic);
        return null;
    }

    /// <summary>Erzeugt eine SEPA-Lastschriftdatei nach ISO 20022 pain.008.001.02.</summary>
    private static byte[] BuildSepaXml(
        ContributionRun run, IReadOnlyList<ResolvedTransaction> transactions, SepaCreditor creditor)
    {
        var items = transactions.Select((transaction, index) =>
        {
            var purposeClaims = string.Join(", ", transaction.Claims.Select(item =>
                $"{item.MemberName} ({item.GroupName})"));
            var purpose = Truncate($"Beitrag {run.ContributionYear}: {purposeClaims}", 140);
            return new SepaDirectDebitTransaction(
                $"E{run.ContributionRunId:N}-{index + 1:D4}",
                transaction.MandateReference,
                transaction.MandateGrantedAt!.Value,
                transaction.AccountHolder,
                transaction.Account!.Iban!,
                transaction.Amount,
                transaction.Currency,
                purpose);
        }).ToList();
        var creditorInfo = new SepaCreditorInfo(creditor.Identifier, creditor.Iban, creditor.Name, creditor.Bic);
        return SepaDirectDebitXmlBuilder.Build(
            $"RV{run.ContributionRunId:N}",
            $"PI{run.ContributionRunId:N}",
            run.PlannedCollectionDate!.Value,
            creditorInfo,
            items);
    }

    /// <summary>Protokolliert eine fachliche Änderung ohne Bankdaten oder Mandatsreferenzen.</summary>
    private void Audit(
        Guid organizationId, Guid actorId, string entityType, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = entityType, EntityId = entityId, Action = action, ChangeSummary = summary,
            OccurredAt = DateTimeOffset.UtcNow
        });

    /// <summary>Ermittelt die Standard-Vorabfrist aus den Organisationseinstellungen oder 14 Tage.</summary>
    private static int DefaultLeadDays(Organization organization)
    {
        var settings = ReadSettings(organization);
        if (settings is { } root && root.TryGetProperty("sepaPreNotificationLeadDays", out var value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var days) && days is >= 0 and <= 365)
            return days;
        return 14;
    }

    /// <summary>Liest die JSON-Systemeinstellungen einer Organisation.</summary>
    private static JsonElement? ReadSettings(Organization organization)
    {
        try
        {
            using var document = JsonDocument.Parse(organization.Settings);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Liest eine nichtleere Zeichenkette aus den Organisationseinstellungen.</summary>
    private static string? SettingString(JsonElement? settings, string name)
    {
        if (settings is not { } root || !root.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>Ermittelt das lokale Kalenderdatum in der Zeitzone der Organisation.</summary>
    private static DateOnly TodayLocal(Organization organization) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone(organization)).DateTime);

    /// <summary>Löst die Zeitzone der Organisation mit sicherem Rückfall auf UTC auf.</summary>
    private static TimeZoneInfo Zone(Organization organization)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(organization.TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>Bildet den Anzeigenamen eines Mitglieds oder Zahlers.</summary>
    private static string? MemberName(Member? member)
    {
        if (member is null) return null;
        if (member.MemberType == "Company")
            return string.IsNullOrWhiteSpace(member.CompanyName) ? "Ohne Firmennamen" : member.CompanyName;
        var name = string.Join(" ", new[] { member.FirstName, member.LastName }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    /// <summary>Erzeugt einen stabilen Schlüssel für ein zahlendes Mitglied oder einen externen Zahler.</summary>
    private static string PayerKey(Guid? payerMemberId, Guid? externalPayerId) =>
        externalPayerId is not null ? $"E:{externalPayerId}" : $"M:{payerMemberId}";

    /// <summary>Maskiert eine IBAN für die Vorschau.</summary>
    private static string MaskIban(string? iban)
    {
        if (string.IsNullOrWhiteSpace(iban)) return "–";
        var normalized = NormalizeIban(iban);
        return normalized.Length <= 8 ? normalized : $"{normalized[..4]}…{normalized[^4..]}";
    }

    /// <summary>Entfernt Leerzeichen aus einer IBAN und schreibt sie in Großbuchstaben.</summary>
    private static string NormalizeIban(string iban) =>
        string.Concat(iban.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();

    /// <summary>Formatiert einen Betrag invariant mit zwei Nachkommastellen.</summary>
    private static string FormatAmount(decimal amount) =>
        amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Kürzt einen XML-Text auf die zulässige Länge.</summary>
    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    /// <summary>Speichert die ausgewertete Forderung samt Prüfergebnis.</summary>
    private sealed record ClaimEvaluation(
        ContributionClaim Claim,
        Member? Member,
        ContributionGroup? Group,
        Guid? PayerMemberId,
        Guid? ExternalPayerId,
        string PayerName,
        string? PayerEmail,
        DirectDebitMandate? Mandate,
        MemberBankAccount? Account,
        string? SkipReason,
        string? Hint,
        bool Included);

    /// <summary>Enthält die aufgelösten Zahler- und Mandatsdaten einer geplanten Lastschrift.</summary>
    private sealed class ResolvedTransaction
    {
        public Guid? PayerMemberId { get; init; }
        public Guid? ExternalPayerId { get; init; }
        public required string PayerName { get; init; }
        public string? PayerEmail { get; init; }
        public required string MandateReference { get; init; }
        public DateOnly? MandateGrantedAt { get; init; }
        public MemberBankAccount? Account { get; init; }
        public required string AccountHolder { get; init; }
        public decimal Amount { get; init; }
        public required string Currency { get; init; }
        public required IReadOnlyList<ResolvedTransactionClaim> Claims { get; init; }
    }

    /// <summary>Verknüpft eine Forderung mit den Anzeigenamen für die Lastschrift.</summary>
    private sealed record ResolvedTransactionClaim(
        ContributionClaim Claim, string MemberName, string GroupName);

    /// <summary>Ergebnis der Prüfung von Mandat und Bankverbindung.</summary>
    private sealed record CollectionResolution(
        DirectDebitMandate? Mandate, MemberBankAccount? Account, string? Error);

    /// <summary>Enthält einen Empfänger der optionalen Vorabinformation mit seinen Beiträgen.</summary>
    private sealed class NotificationRecipient
    {
        public required string Key { get; init; }
        public Guid? PayerMemberId { get; init; }
        public Guid? ExternalPayerId { get; init; }
        public required string Name { get; init; }
        public required string Email { get; init; }
        public List<ContributionRunClaimResponse> Claims { get; } = [];
    }

    /// <summary>Speichert validierte Gläubigerangaben für die SEPA-Datei.</summary>
    private sealed record SepaCreditor(string Identifier, string Iban, string Name, string? Bic);

    /// <summary>Enthält die berechnete Vorschau eines Beitragslaufs.</summary>
    private sealed record RunComputation(
        ContributionRunResponse Response,
        IReadOnlyList<ResolvedTransaction> Transactions,
        IReadOnlyList<ContributionRunPreNotification> PreNotifications);
}
