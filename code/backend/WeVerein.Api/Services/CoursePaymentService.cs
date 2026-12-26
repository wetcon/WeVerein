using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet gebündelte Kursläufe über alle Kurse und erzeugt SEPA-Dateien mit der gemeinsamen Vorlage.</summary>
public sealed class CoursePaymentService(WeVereinDbContext db) : ICoursePaymentService
{
    private const string DraftStatus = "Draft";
    private const string ExportedStatus = "Exported";
    private const string CollectedStatus = "Collected";

    /// <summary>Listet alle Kursläufe der Organisation mit zusammengefassten Kennzahlen.</summary>
    public async Task<IReadOnlyList<CoursePaymentRunSummaryResponse>> ListAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var runs = await db.CoursePaymentRuns.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.CoursePaymentRunId)
            .ToListAsync(cancellationToken);
        var result = new List<CoursePaymentRunSummaryResponse>(runs.Count);
        foreach (var run in runs)
        {
            var computation = await ComputeRunAsync(run, cancellationToken);
            result.Add(ToSummary(run, computation.Response));
        }
        return result;
    }

    /// <summary>Liefert einen Kurslauf mit Vorschau, Blockern und Dateistatus.</summary>
    public async Task<CoursePaymentRunResponse?> GetAsync(
        Guid organizationId, Guid runId, CancellationToken cancellationToken)
    {
        var run = await db.CoursePaymentRuns.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId, cancellationToken);
        if (run is null) return null;
        return (await ComputeRunAsync(run, cancellationToken)).Response;
    }

    /// <summary>Legt einen vorbereiteten Kurslauf über alle offenen Kursgebühren an.</summary>
    public async Task<CoursePaymentRunResponse> CreateAsync(
        Guid organizationId, Guid actorId, CreateCoursePaymentRunRequest request, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var run = new CoursePaymentRun
        {
            CoursePaymentRunId = Guid.NewGuid(), OrganizationId = organizationId, Status = DraftStatus,
            PlannedCollectionDate = request.PlannedCollectionDate, CreatedAt = now, UpdatedAt = now
        };
        db.CoursePaymentRuns.Add(run);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CoursePaymentRun", EntityId = run.CoursePaymentRunId, Action = "CoursePaymentRunCreated",
            ChangeSummary = "Kurslauf für offene Kursgebühren angelegt.", OccurredAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        return (await ComputeRunAsync(run, cancellationToken)).Response;
    }

    /// <summary>Löscht einen noch nicht exportierten Kurslauf.</summary>
    public async Task<bool> DeleteAsync(
        Guid organizationId, Guid actorId, Guid runId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.CoursePaymentRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId, cancellationToken);
        if (run is null) return false;
        await db.Entry(run).ReloadAsync(cancellationToken);
        if (run.Status != DraftStatus) throw new InvalidOperationException("Nur vorbereitete Kursläufe können gelöscht werden.");
        db.CoursePaymentRuns.Remove(run);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CoursePaymentRun", EntityId = runId, Action = "CoursePaymentRunDeleted",
            ChangeSummary = "Vorbereiteter Kurslauf gelöscht.", OccurredAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Erzeugt nach Bestätigung die SEPA-Datei für alle einziehbaren Kursgebühren.</summary>
    public async Task<CoursePaymentRunResponse?> ExportAsync(
        Guid organizationId, Guid actorId, Guid runId, ExportCoursePaymentRunRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.Confirmed)
            throw new ArgumentException("Die Erzeugung der Lastschriftdatei muss ausdrücklich bestätigt werden.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.CoursePaymentRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId, cancellationToken);
        if (run is null) return null;
        await db.Entry(run).ReloadAsync(cancellationToken);
        if (run.Status != DraftStatus)
            throw new InvalidOperationException("Der Kurslauf wurde bereits exportiert oder abgeschlossen.");
        var computation = await ComputeRunAsync(run, cancellationToken);
        if (computation.Response.ExportBlockers.Count > 0)
            throw new InvalidOperationException(string.Join(" ", computation.Response.ExportBlockers));
        var organization = await db.Organizations.AsNoTracking().SingleAsync(item =>
            item.OrganizationId == organizationId, cancellationToken);
        var creditorError = ResolveCreditor(organization, out var creditor);
        if (creditorError is not null || creditor is null)
            throw new InvalidOperationException(creditorError ?? "Die SEPA-Gläubigerdaten sind unvollständig.");
        var transactions = computation.Transactions;
        if (transactions.Count == 0)
            throw new InvalidOperationException("Es sind keine einziehbaren Kursgebühren vorhanden.");
        var xml = SepaDirectDebitXmlBuilder.Build(
            $"CK{run.CoursePaymentRunId:N}",
            $"CPI{run.CoursePaymentRunId:N}",
            run.PlannedCollectionDate!.Value,
            creditor,
            transactions.Select((item, index) => new SepaDirectDebitTransaction(
                $"K{run.CoursePaymentRunId:N}-{index + 1:D4}",
                item.MandateReference,
                item.MandateGrantedAt,
                item.AccountHolder,
                item.Iban,
                item.Amount,
                item.Currency,
                item.Purpose)).ToList());
        var now = DateTimeOffset.UtcNow;
        var paymentFile = new PaymentFile
        {
            PaymentFileId = Guid.NewGuid(), OrganizationId = organizationId, PaymentType = "CourseDirectDebit",
            ContributionRunId = null, TransactionCount = transactions.Count,
            TotalAmount = transactions.Sum(item => item.Amount), CreatedAt = now, Status = "Created",
            FileName = $"kurs-lastschrift-{run.CoursePaymentRunId.ToString("N")[..8]}.xml", FileData = xml
        };
        db.PaymentFiles.Add(paymentFile);
        var enrollmentIds = transactions.Select(item => item.CourseEnrollmentId).Distinct().ToArray();
        var enrollments = await db.CourseEnrollments.Where(item =>
            item.OrganizationId == organizationId && enrollmentIds.Contains(item.CourseEnrollmentId))
            .ToListAsync(cancellationToken);
        foreach (var enrollment in enrollments) await db.Entry(enrollment).ReloadAsync(cancellationToken);
        if (enrollments.Count != enrollmentIds.Length || enrollments.Any(item =>
                item.PaymentStatus != "Open" || item.CoursePaymentRunId != null))
            throw new InvalidOperationException("Eine Kursanmeldung hat sich inzwischen geändert. Bitte laden Sie den Kurslauf neu.");
        foreach (var enrollment in enrollments)
        {
            enrollment.PaymentStatus = "Included";
            enrollment.CoursePaymentRunId = runId;
        }
        run.PaymentFileId = paymentFile.PaymentFileId;
        run.Status = ExportedStatus;
        run.UpdatedAt = now;
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CoursePaymentRun", EntityId = runId, Action = "CoursePaymentRunExported",
            ChangeSummary = $"Kurslauf als SEPA-Lastschriftdatei mit {transactions.Count} Transaktionen erstellt.",
            OccurredAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await ComputeRunAsync(run, cancellationToken)).Response;
    }

    /// <summary>Bestätigt den Einzug und schreibt Abbuchungsereignisse für die Mitgliederhistorie.</summary>
    public async Task<CoursePaymentRunResponse?> ConfirmCollectionAsync(
        Guid organizationId, Guid actorId, Guid runId, ConfirmCoursePaymentCollectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.Confirmed)
            throw new ArgumentException("Der erfolgreiche Einzug muss ausdrücklich bestätigt werden.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.CoursePaymentRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId, cancellationToken);
        if (run is null) return null;
        await db.Entry(run).ReloadAsync(cancellationToken);
        if (run.Status == CollectedStatus)
            throw new InvalidOperationException("Der Einzug dieses Kurslaufs wurde bereits bestätigt.");
        if (run.Status != ExportedStatus)
            throw new InvalidOperationException("Der Kurslauf wurde noch nicht exportiert.");
        var now = DateTimeOffset.UtcNow;
        var enrollments = await db.CourseEnrollments.Where(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId &&
            item.PaymentStatus == "Included").ToListAsync(cancellationToken);
        foreach (var enrollment in enrollments)
        {
            await db.Entry(enrollment).ReloadAsync(cancellationToken);
            var amount = enrollment.Status == "Cancelled" ? enrollment.CancellationFee : enrollment.PriceAtEnrollment;
            enrollment.PaymentStatus = "Paid";
            enrollment.PaidAt = now;
            db.CoursePaymentEvents.Add(new CoursePaymentEvent
            {
                CoursePaymentEventId = Guid.NewGuid(), OrganizationId = organizationId,
                CourseEnrollmentId = enrollment.CourseEnrollmentId, CoursePaymentRunId = runId,
                Kind = "Charge", Amount = amount, Currency = enrollment.Currency, OccurredAt = now
            });
        }
        run.Status = CollectedStatus;
        run.UpdatedAt = now;
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CoursePaymentRun", EntityId = runId, Action = "CoursePaymentRunCollectionConfirmed",
            ChangeSummary = $"Erfolgreichen Einzug für Kurslauf mit {enrollments.Count} Kursgebühren bestätigt.",
            OccurredAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await ComputeRunAsync(run, cancellationToken)).Response;
    }

    /// <summary>Erfasst eine Rückgabe für eine Anmeldung des Kurslaufs und protokolliert das Stornoereignis.</summary>
    public async Task<CoursePaymentRunResponse?> ReturnEnrollmentAsync(
        Guid organizationId, Guid actorId, Guid runId, Guid enrollmentId, ReturnCoursePaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            throw new ArgumentException("Für die Rückgabe ist ein Grund mit höchstens 500 Zeichen erforderlich.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var run = await db.CoursePaymentRuns.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId, cancellationToken);
        if (run is null) return null;
        await db.Entry(run).ReloadAsync(cancellationToken);
        var enrollment = await db.CourseEnrollments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId &&
            item.CourseEnrollmentId == enrollmentId, cancellationToken);
        if (enrollment is null) return null;
        await db.Entry(enrollment).ReloadAsync(cancellationToken);
        if (enrollment.PaymentStatus is not ("Included" or "Paid"))
            throw new InvalidOperationException("Nur enthaltene oder eingezogene Kursgebühren können zurückgegeben werden.");
        var reason = request.Reason.Trim();
        var now = DateTimeOffset.UtcNow;
        var charge = await db.CoursePaymentEvents.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CoursePaymentRunId == runId &&
            item.CourseEnrollmentId == enrollmentId && item.Kind == "Charge", cancellationToken);
        var amount = charge?.Amount ?? (enrollment.Status == "Cancelled" ? enrollment.CancellationFee : enrollment.PriceAtEnrollment);
        enrollment.PaymentStatus = "Failed";
        run.UpdatedAt = now;
        db.CoursePaymentEvents.Add(new CoursePaymentEvent
        {
            CoursePaymentEventId = Guid.NewGuid(), OrganizationId = organizationId,
            CourseEnrollmentId = enrollmentId, CoursePaymentRunId = runId, Kind = "Return",
            Amount = amount, Currency = enrollment.Currency, OccurredAt = now, Reason = reason
        });
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CourseEnrollment", EntityId = enrollmentId, Action = "CoursePaymentReturned",
            ChangeSummary = $"Rückgabe gemeldet: {reason}", OccurredAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await ComputeRunAsync(run, cancellationToken)).Response;
    }

    /// <summary>Berechnet Positionen, einzuziehende Transaktionen und Exportblocker eines Kurslaufs.</summary>
    private async Task<RunComputation> ComputeRunAsync(CoursePaymentRun run, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().SingleAsync(item =>
            item.OrganizationId == run.OrganizationId, cancellationToken);
        var enrollmentQuery = db.CourseEnrollments.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId &&
            (item.CoursePaymentRunId == run.CoursePaymentRunId ||
             (item.CoursePaymentRunId == null && item.PaymentStatus == "Open" &&
              (item.Status == "Confirmed" || (item.Status == "Cancelled" && item.CancellationFee > 0)))));
        var enrollments = await enrollmentQuery.OrderBy(item => item.CourseId).ThenBy(item => item.CreatedAt)
            .ThenBy(item => item.CourseEnrollmentId).ToListAsync(cancellationToken);
        var courseIds = enrollments.Select(item => item.CourseId).Distinct().ToArray();
        var courses = await db.Courses.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId && courseIds.Contains(item.CourseId))
            .ToDictionaryAsync(item => item.CourseId, cancellationToken);
        var memberIds = enrollments.Where(item => item.MemberId != null).Select(item => item.MemberId!.Value).Distinct().ToArray();
        var participantIds = enrollments.Where(item => item.ParticipantId != null).Select(item => item.ParticipantId!.Value).Distinct().ToArray();
        var bookingMemberIds = enrollments.Where(item => item.MemberId != null).Select(item => item.MemberId!.Value)
            .Concat(enrollments.Where(item => item.PayerMemberId != null).Select(item => item.PayerMemberId!.Value))
            .Distinct().ToArray();
        var payerAssignments = await db.ContributionPayerAssignments.AsNoTracking().Where(item =>
                item.OrganizationId == run.OrganizationId && bookingMemberIds.Contains(item.MemberId))
            .ToDictionaryAsync(item => item.MemberId, cancellationToken);
        Guid? EffectivePayerMemberId(CourseEnrollment enrollment)
        {
            var bookingMemberId = enrollment.MemberId ?? enrollment.PayerMemberId;
            if (bookingMemberId is { } memberId && payerAssignments.TryGetValue(memberId, out var assignment))
            {
                if (assignment.ExternalPayerId is not null) return null;
                if (assignment.PayerMemberId is { } assignedPayerId) return assignedPayerId;
            }
            return enrollment.MemberId ?? enrollment.PayerMemberId;
        }
        Guid? EffectiveExternalPayerId(CourseEnrollment enrollment)
        {
            var bookingMemberId = enrollment.MemberId ?? enrollment.PayerMemberId;
            return bookingMemberId is { } memberId && payerAssignments.TryGetValue(memberId, out var assignment)
                ? assignment.ExternalPayerId : null;
        }
        var payerMemberIds = enrollments.Select(EffectivePayerMemberId).Where(id => id is not null)
            .Select(id => id!.Value).Distinct().ToArray();
        var externalPayerIds = enrollments.Select(EffectiveExternalPayerId).Where(id => id is not null)
            .Select(id => id!.Value).Distinct().ToArray();
        var allMemberIds = memberIds.Concat(payerMemberIds).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId && allMemberIds.Contains(item.MemberId))
            .ToDictionaryAsync(item => item.MemberId, cancellationToken);
        var participants = await db.Participants.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId && participantIds.Contains(item.ParticipantId))
            .ToDictionaryAsync(item => item.ParticipantId, cancellationToken);
        var externalPayers = externalPayerIds.Length == 0
            ? new Dictionary<Guid, ExternalPayer>()
            : await db.ExternalPayers.AsNoTracking().Where(item =>
                    item.OrganizationId == run.OrganizationId && externalPayerIds.Contains(item.ExternalPayerId))
                .ToDictionaryAsync(item => item.ExternalPayerId, cancellationToken);
        var accounts = await db.MemberBankAccounts.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId &&
            ((item.PayerMemberId != null && payerMemberIds.Contains(item.PayerMemberId.Value)) ||
             (item.ExternalPayerId != null && externalPayerIds.Contains(item.ExternalPayerId.Value))))
            .ToListAsync(cancellationToken);
        var mandates = await db.DirectDebitMandates.AsNoTracking().Where(item =>
            item.OrganizationId == run.OrganizationId &&
            ((item.PayerMemberId != null && payerMemberIds.Contains(item.PayerMemberId.Value)) ||
             (item.ExternalPayerId != null && externalPayerIds.Contains(item.ExternalPayerId.Value))))
            .ToListAsync(cancellationToken);
        var items = new List<CoursePaymentItemResponse>();
        var transactions = new List<ResolvedCourseTransaction>();
        var runEvents = await db.CoursePaymentEvents.AsNoTracking().Where(item =>
                item.OrganizationId == run.OrganizationId && item.CoursePaymentRunId == run.CoursePaymentRunId)
            .ToListAsync(cancellationToken);
        var plannedDate = run.PlannedCollectionDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var enrollment in enrollments)
        {
            courses.TryGetValue(enrollment.CourseId, out var course);
            var title = course?.Title ?? "Unbekannter Kurs";
            members.TryGetValue(enrollment.MemberId ?? Guid.Empty, out var member);
            participants.TryGetValue(enrollment.ParticipantId ?? Guid.Empty, out var participant);
            var participantName = participant is not null
                ? ParticipantName(participant)
                : member is not null ? MemberName(member) : enrollment.PayerName ?? "Teilnehmende Person";
            var payerMemberId = EffectivePayerMemberId(enrollment);
            var externalPayerId = EffectiveExternalPayerId(enrollment);
            members.TryGetValue(payerMemberId ?? Guid.Empty, out var payerMember);
            externalPayers.TryGetValue(externalPayerId ?? Guid.Empty, out var externalPayer);
            var payerName = externalPayer is not null ? externalPayer.Name
                : payerMember is not null ? MemberName(payerMember)
                : enrollment.PayerName ?? participantName;
            var assignedToRun = enrollment.CoursePaymentRunId == run.CoursePaymentRunId;
            var recordedAmount = assignedToRun
                ? runEvents.FirstOrDefault(item => item.CourseEnrollmentId == enrollment.CourseEnrollmentId && item.Kind == "Charge")?.Amount
                  ?? runEvents.FirstOrDefault(item => item.CourseEnrollmentId == enrollment.CourseEnrollmentId && item.Kind == "Return")?.Amount
                : null;
            var amount = recordedAmount ?? (enrollment.Status == "Cancelled" ? enrollment.CancellationFee : enrollment.PriceAtEnrollment);
            var isOpenCandidate = !assignedToRun && enrollment.PaymentStatus == "Open";
            string? skipReason = null;
            string? merchantMandate = null;
            ResolvedCollection? resolved = null;
            if (assignedToRun)
            {
                if (enrollment.PaymentStatus == "Failed") skipReason = "Rückgabe erfasst.";
                merchantMandate = enrollment.PayerMandateReference;
            }
            else if (isOpenCandidate)
            {
                resolved = ResolveCollection(enrollment, plannedDate, payerMemberId, externalPayerId, payerName,
                    accounts, mandates);
                if (resolved.Error is not null)
                {
                    skipReason = resolved.Error;
                }
                else
                {
                    merchantMandate = resolved.MandateReference;
                    transactions.Add(new ResolvedCourseTransaction(
                        enrollment.CourseEnrollmentId, participantName,
                        resolved.AccountHolder ?? payerName,
                        resolved.Iban ?? "", resolved.MandateReference ?? "", resolved.MandateGrantedAt ?? plannedDate,
                        amount, enrollment.Currency, $"Kurs {title}: {participantName}"));
                }
            }
            var included = assignedToRun ? enrollment.PaymentStatus is "Included" or "Paid" : resolved is { Error: null };
            items.Add(new CoursePaymentItemResponse(
                enrollment.CourseEnrollmentId, enrollment.CourseId, title, enrollment.MemberId,
                enrollment.ParticipantId, participantName, payerName,
                amount, enrollment.Currency, included, skipReason, enrollment.PaymentStatus, merchantMandate));
        }
        var paymentFile = run.PaymentFileId is null ? null : await db.PaymentFiles.AsNoTracking()
            .Where(item => item.OrganizationId == run.OrganizationId && item.PaymentFileId == run.PaymentFileId)
            .Select(item => new CoursePaymentFileResponse(item.PaymentFileId, item.FileName, item.TransactionCount,
                item.TotalAmount, item.CreatedAt, item.Status)).SingleOrDefaultAsync(cancellationToken);
        var blockers = new List<string>();
        if (run.PlannedCollectionDate is null) blockers.Add("Geplantes Einzugsdatum fehlt.");
        if (run.Status == DraftStatus && transactions.Count == 0) blockers.Add("Keine einziehbaren Kursgebühren vorhanden.");
        var creditorError = ResolveCreditor(organization, out _);
        if (creditorError is not null) blockers.Add(creditorError);
        var response = new CoursePaymentRunResponse(
            run.CoursePaymentRunId, run.Status, run.PlannedCollectionDate, run.CreatedAt,
            items, blockers, paymentFile);
        return new RunComputation(response, transactions);
    }

    /// <summary>Prüft Mandat und Bankverbindung einer Kursanmeldung mit den Daten des effektiven Zahlers.</summary>
    private static ResolvedCollection ResolveCollection(
        CourseEnrollment enrollment, DateOnly plannedDate,
        Guid? payerMemberId, Guid? externalPayerId, string payerName,
        IReadOnlyList<MemberBankAccount> accounts, IReadOnlyList<DirectDebitMandate> mandates)
    {
        if (!string.IsNullOrWhiteSpace(enrollment.PayerIban) &&
            !string.IsNullOrWhiteSpace(enrollment.PayerMandateReference) &&
            enrollment.PayerMandateGrantedAt is not null)
        {
            var normalized = SepaDirectDebitXmlBuilder.NormalizeIban(enrollment.PayerIban);
            if (!DfbNetPaymentImporter.IsValidIban(normalized))
                return new ResolvedCollection(null, null, null, null, "IBAN der SEPA-Verbindung ist ungültig.");
            if (enrollment.PayerMandateReference.Length > 35)
                return new ResolvedCollection(null, null, null, null, "Mandatsreferenz ist zu lang.");
            if (plannedDate < enrollment.PayerMandateGrantedAt.Value)
                return new ResolvedCollection(null, null, null, null, "Mandat gilt noch nicht.");
            return new ResolvedCollection(enrollment.PayerMandateReference, enrollment.PayerMandateGrantedAt,
                string.IsNullOrWhiteSpace(enrollment.PayerAccountHolder) ? payerName : enrollment.PayerAccountHolder,
                normalized, null);
        }
        if (payerMemberId is null && externalPayerId is null)
            return new ResolvedCollection(null, null, null, null, "Keine SEPA-Verbindung hinterlegt.");
        static bool BelongsToPayerAccount(MemberBankAccount item, Guid? memberId, Guid? externalId) =>
            (externalId is not null && item.ExternalPayerId == externalId && item.PayerMemberId is null) ||
            (externalId is null && memberId is not null && item.PayerMemberId == memberId && item.ExternalPayerId is null);
        static bool BelongsToPayerMandate(DirectDebitMandate item, Guid? memberId, Guid? externalId) =>
            (externalId is not null && item.ExternalPayerId == externalId && item.PayerMemberId is null) ||
            (externalId is null && memberId is not null && item.PayerMemberId == memberId && item.ExternalPayerId is null);
        var matchingMandates = mandates.Where(item => BelongsToPayerMandate(item, payerMemberId, externalPayerId)).ToList();
        var matchingAccounts = accounts.Where(item => BelongsToPayerAccount(item, payerMemberId, externalPayerId)).ToList();
        string? firstError = null;
        foreach (var mandate in matchingMandates.OrderBy(item => item.DirectDebitMandateId))
        {
            if (mandate.Status != "Active") { firstError ??= "Mandat ist nicht aktiv."; continue; }
            if (mandate.RequiresReview) { firstError ??= "Mandat muss geprüft werden."; continue; }
            if (mandate.GrantedAt is null) { firstError ??= "Mandatsdatum fehlt."; continue; }
            if (mandate.ValidFrom is { } validFrom && plannedDate < validFrom)
            { firstError ??= $"Mandat gilt erst ab {validFrom:dd.MM.yyyy}."; continue; }
            if (string.IsNullOrWhiteSpace(mandate.MandateReference)) { firstError ??= "Mandatsreferenz fehlt."; continue; }
            if (mandate.MandateReference.Length > 35) { firstError ??= "Mandatsreferenz ist zu lang."; continue; }
            var account = mandate.MemberBankAccountId is { } accountId
                ? matchingAccounts.FirstOrDefault(item => item.MemberBankAccountId == accountId)
                : matchingAccounts.FirstOrDefault(HasUsableIban);
            if (account is null || !HasUsableIban(account))
            {
                firstError ??= "Keine verwendbare Bankverbindung.";
                continue;
            }
            return new ResolvedCollection(mandate.MandateReference, mandate.GrantedAt,
                string.IsNullOrWhiteSpace(account.AccountHolder) ? payerName : account.AccountHolder,
                SepaDirectDebitXmlBuilder.NormalizeIban(account.Iban!), null);
        }
        if (matchingMandates.Count == 0) return new ResolvedCollection(null, null, null, null, "Kein gültiges Mandat.");
        return new ResolvedCollection(null, null, null, null, firstError ?? "Kein gültiges Mandat.");
    }

    /// <summary>Prüft, ob eine Bankverbindung eine gültige IBAN besitzt.</summary>
    private static bool HasUsableIban(MemberBankAccount account) =>
        !string.IsNullOrWhiteSpace(account.Iban) &&
        DfbNetPaymentImporter.IsValidIban(SepaDirectDebitXmlBuilder.NormalizeIban(account.Iban));

    /// <summary>Prüft die SEPA-Gläubigerangaben aus den Organisationseinstellungen.</summary>
    private static string? ResolveCreditor(Organization organization, out SepaCreditorInfo? creditor)
    {
        creditor = null;
        try
        {
            using var document = JsonDocument.Parse(organization.Settings);
            var root = document.RootElement;
            string? GetString(string name) =>
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? (string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString()!.Trim())
                    : null;
            var creditorId = GetString("sepaCreditorIdentifier");
            if (creditorId is null) return "Gläubiger-ID in den Systemeinstellungen fehlt.";
            creditorId = string.Concat(creditorId.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
            if (creditorId.Length is < 1 or > 35) return "Gläubiger-ID in den Systemeinstellungen ist ungültig.";
            var creditorIban = GetString("sepaCreditorIban");
            if (creditorIban is null) return "Gläubiger-IBAN in den Systemeinstellungen fehlt.";
            creditorIban = SepaDirectDebitXmlBuilder.NormalizeIban(creditorIban);
            if (!DfbNetPaymentImporter.IsValidIban(creditorIban)) return "Gläubiger-IBAN in den Systemeinstellungen ist ungültig.";
            var creditorName = GetString("sepaCreditorName") ?? organization.Name;
            if (string.IsNullOrWhiteSpace(creditorName)) return "Gläubigername fehlt.";
            var creditorBic = GetString("sepaCreditorBic")?.ToUpperInvariant();
            if (creditorBic is not null && !IsValidBic(creditorBic)) return "Gläubiger-BIC in den Systemeinstellungen ist ungültig.";
            creditor = new SepaCreditorInfo(creditorId, creditorIban, creditorName, creditorBic);
            return null;
        }
        catch (JsonException)
        {
            return "Die Systemeinstellungen enthalten ungültige SEPA-Daten.";
        }
    }

    /// <summary>Prüft das Format eines BIC mit 8 oder 11 Zeichen.</summary>
    private static bool IsValidBic(string value) =>
        value.Length is 8 or 11 && value.Take(6).All(character => character is >= 'A' and <= 'Z') &&
        value.Skip(6).All(char.IsAsciiLetterOrDigit);

    /// <summary>Bildet eine kompakte Zusammenfassung eines Kurslaufs für Listenansichten.</summary>
    private static CoursePaymentRunSummaryResponse ToSummary(
        CoursePaymentRun run, CoursePaymentRunResponse response) =>
        new(run.CoursePaymentRunId, run.Status, run.PlannedCollectionDate, run.CreatedAt,
            response.Items.Count, response.Items.Count(item => item.Included),
            response.Items.Count(item => !item.Included),
            response.Items.Where(item => item.Included).Sum(item => item.Amount),
            response.PaymentFile?.PaymentFileId, response.PaymentFile?.FileName);

    /// <summary>Bildet den Anzeigenamen eines Mitglieds aus Firmen- oder Personendaten.</summary>
    private static string MemberName(Member member) =>
        member.MemberType == "Company" && !string.IsNullOrWhiteSpace(member.CompanyName)
            ? member.CompanyName
            : string.Join(" ", new[] { member.FirstName, member.LastName }.Where(value => !string.IsNullOrWhiteSpace(value))) is { Length: > 0 } name
                ? name : member.CompanyName ?? "Mitglied";

    /// <summary>Bildet den Anzeigenamen einer Teilnehmerperson.</summary>
    private static string ParticipantName(Participant participant) =>
        !string.IsNullOrWhiteSpace(participant.CompanyName) && string.IsNullOrWhiteSpace(participant.FirstName) && string.IsNullOrWhiteSpace(participant.LastName)
            ? participant.CompanyName
            : string.Join(" ", new[] { participant.FirstName, participant.LastName }.Where(value => !string.IsNullOrWhiteSpace(value))) is { Length: > 0 } name
                ? name : participant.CompanyName ?? "Teilnehmende Person";

    /// <summary>Speichert die aufgelösten Einzugsdaten einer Kursanmeldung für den Dateiexport.</summary>
    private sealed record ResolvedCollection(
        string? MandateReference, DateOnly? MandateGrantedAt, string? AccountHolder, string? Iban, string? Error);

    /// <summary>Enthält eine exportfähige Kursgebühr mit Zahler- und Mandatsdaten.</summary>
    private sealed record ResolvedCourseTransaction(
        Guid CourseEnrollmentId, string ParticipantName, string AccountHolder, string Iban,
        string MandateReference, DateOnly MandateGrantedAt, decimal Amount, string Currency, string Purpose);

    /// <summary>Bündelt die Antwort eines Kurslaufs mit den berechneten Transaktionen.</summary>
    private sealed record RunComputation(
        CoursePaymentRunResponse Response, IReadOnlyList<ResolvedCourseTransaction> Transactions);
}
