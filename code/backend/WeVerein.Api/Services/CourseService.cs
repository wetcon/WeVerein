using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;

namespace WeVerein.Api.Services;

/// <summary>Implementiert Kursprogramm, Anmeldungen, Warteliste, Nachweise, Teilnehmer und Double-Opt-in.</summary>
public sealed class CourseService(
    WeVereinDbContext db,
    IEmailSender emailSender,
    ISmtpSettingsService? smtpSettings = null,
    INotificationEmailService? notifications = null) : ICourseService
{
    private static readonly string[] FormFieldTypes = ["Text", "Textarea", "Checkbox", "Date", "Email"];
    private static readonly string[] ActiveSpotStatuses = ["Confirmed", "PendingConfirmation", "Offered"];

    /// <summary>Prüft, ob das Konto über Kursrechte oder eine Kursleitung verfügt.</summary>
    public async Task<bool> HasCourseAccessAsync(
        Guid organizationId, Guid administratorId, CancellationToken cancellationToken)
    {
        var permissions = await EffectivePermissions.GetAsync(db, organizationId, administratorId, cancellationToken);
        return permissions.Contains("courses.read") || permissions.Contains("courses.write") ||
               await db.CourseLeaderAssignments.AsNoTracking().AnyAsync(item =>
                   item.OrganizationId == organizationId && item.AdministratorId == administratorId, cancellationToken);
    }

    /// <summary>Liefert Organisationskennung und Mitgliederbereich-Link für die Kursansicht.</summary>
    public async Task<CourseEmbedSettingsResponse> GetEmbedSettingsAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId, cancellationToken)
            ?? throw new KeyNotFoundException("Organisation nicht gefunden.");
        return new CourseEmbedSettingsResponse(organizationId, ReadCourseMemberPortalUrl(organization));
    }

    /// <summary>Speichert den konfigurierbaren Mitgliederbereich-Link in den Vereinseinstellungen.</summary>
    public async Task<CourseEmbedSettingsResponse> UpdateEmbedSettingsAsync(
        Guid organizationId, Guid actorId, CourseEmbedSettingsRequest request, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId, cancellationToken)
            ?? throw new KeyNotFoundException("Organisation nicht gefunden.");
        var url = string.IsNullOrWhiteSpace(request.MemberPortalUrl) ? null : request.MemberPortalUrl.Trim();
        if (url is not null)
        {
            if (url.Length > 500)
                throw new ArgumentException("Der Link zum Mitgliederbereich darf höchstens 500 Zeichen lang sein.");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme is not ("http" or "https")))
                throw new ArgumentException("Der Link zum Mitgliederbereich muss eine gültige http- oder https-Adresse sein.");
        }
        var settings = ReadSettingsObject(organization.Settings);
        if (url is null) settings.Remove("courseMemberPortalUrl");
        else settings["courseMemberPortalUrl"] = url;
        organization.Settings = JsonSerializer.Serialize(settings);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CourseSettings", EntityId = organizationId, Action = "CourseEmbedSettingsUpdated",
            ChangeSummary = "Einstellungen für die Kursansicht geändert.", OccurredAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        return new CourseEmbedSettingsResponse(organizationId, url);
    }

    /// <summary>Listet Kurse der Organisation oder nur die Kurse der eigenen Kursleitung.</summary>
    public async Task<IReadOnlyList<CourseResponse>> ListCoursesAsync(
        Guid organizationId, Guid administratorId, CancellationToken cancellationToken)
    {
        var permissions = await EffectivePermissions.GetAsync(db, organizationId, administratorId, cancellationToken);
        var readAll = permissions.Contains("courses.read") || permissions.Contains("courses.write");
        IQueryable<Course> query = db.Courses.AsNoTracking().Where(item => item.OrganizationId == organizationId);
        if (!readAll)
        {
            var assignedIds = db.CourseLeaderAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.AdministratorId == administratorId)
                .Select(item => item.CourseId);
            query = query.Where(item => assignedIds.Contains(item.CourseId));
        }
        var courses = await query.OrderByDescending(item => item.IsPublished).ThenBy(item => item.Title)
            .ThenBy(item => item.CourseId).ToListAsync(cancellationToken);
        var result = new List<CourseResponse>(courses.Count);
        foreach (var course in courses) result.Add(await BuildCourseResponseAsync(course, cancellationToken));
        return result;
    }

    /// <summary>Liefert einen einzelnen lesbaren Kurs der Organisation.</summary>
    public async Task<CourseResponse?> GetCourseAsync(
        Guid organizationId, Guid administratorId, Guid courseId, CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId, cancellationToken);
        if (course is null || !await CanReadCourseAsync(organizationId, administratorId, courseId, cancellationToken)) return null;
        return await BuildCourseResponseAsync(course, cancellationToken);
    }

    /// <summary>Legt einen Kurs samt Terminen, Leitung und Zusatzfragen an.</summary>
    public async Task<CourseResponse> CreateCourseAsync(
        Guid organizationId, Guid actorId, CourseRequest request, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var course = new Course
        {
            CourseId = Guid.NewGuid(), OrganizationId = organizationId, Title = "", Currency = "EUR",
            CreatedAt = now, UpdatedAt = now
        };
        await ApplyCourseRequestAsync(organizationId, course, request, true, cancellationToken);
        db.Courses.Add(course);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "Course", EntityId = course.CourseId,
            Action = course.IsPublished ? "CoursePublished" : "CourseCreated",
            ChangeSummary = course.IsPublished ? $"Kurs veröffentlicht: {course.Title}" : $"Kurs angelegt: {course.Title}",
            OccurredAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        return await BuildCourseResponseAsync(course, cancellationToken);
    }

    /// <summary>Ändert einen Kurs und protokolliert Veröffentlichung und Änderungen.</summary>
    public async Task<CourseResponse?> UpdateCourseAsync(
        Guid organizationId, Guid actorId, Guid courseId, CourseRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var course = await db.Courses.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId, cancellationToken);
        if (course is null) return null;
        await db.Entry(course).ReloadAsync(cancellationToken);
        var wasPublished = course.IsPublished;
        await ApplyCourseRequestAsync(organizationId, course, request, false, cancellationToken);
        if (course.MaxParticipants < await CountActiveSpotsAsync(organizationId, courseId, cancellationToken))
            throw new ArgumentException("Die Höchstteilnehmerzahl darf nicht unter der Zahl der reservierten Plätze liegen.");
        course.UpdatedAt = DateTimeOffset.UtcNow;
        var action = !wasPublished && course.IsPublished ? "CoursePublished" : "CourseUpdated";
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "Course", EntityId = course.CourseId, Action = action,
            ChangeSummary = action == "CoursePublished" ? $"Kurs veröffentlicht: {course.Title}" : $"Kurs geändert: {course.Title}",
            OccurredAt = course.UpdatedAt
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return await BuildCourseResponseAsync(course, cancellationToken);
    }

    /// <summary>Liefert aktive Administrationskonten mit Kurs-Leserecht als mögliche Kursleitung aus der Datenbank.</summary>
    public async Task<IReadOnlyList<CourseLeaderResponse>> ListAvailableLeadersAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && item.Status == "Active")
            .OrderBy(item => item.LastName).ThenBy(item => item.FirstName).ThenBy(item => item.Email)
            .ToListAsync(cancellationToken);
        var result = new List<CourseLeaderResponse>();
        foreach (var item in users)
        {
            var permissions = await EffectivePermissions.GetAsync(db, organizationId, item.Id, cancellationToken);
            if (!permissions.Contains("courses.read")) continue;
            result.Add(new CourseLeaderResponse(
                item.Id,
                string.Join(" ", new[] { item.FirstName, item.LastName }.Where(value => !string.IsNullOrWhiteSpace(value))) is { Length: > 0 } name
                    ? name : item.Email ?? "Administration",
                item.Email ?? ""));
        }
        return result;
    }

    /// <summary>Listet alle Anmeldungen eines Kurses inklusive Warteliste und Zahlungsstatus.</summary>
    public async Task<IReadOnlyList<CourseEnrollmentAdminResponse>?> ListEnrollmentsAsync(
        Guid organizationId, Guid administratorId, Guid courseId, CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId, cancellationToken);
        if (course is null) return null;
        if (!await CanReadCourseAsync(organizationId, administratorId, courseId, cancellationToken))
            throw new UnauthorizedAccessException("Kein Zugriff auf diesen Kurs.");
        return await LoadEnrollmentResponsesAsync(course, cancellationToken);
    }

    /// <summary>Storniert eine Anmeldung und lässt bei freiem Platz den nächsten Nachrücker zu.</summary>
    public async Task<CourseEnrollmentAdminResponse?> CancelEnrollmentAsync(
        Guid organizationId, Guid actorId, Guid courseId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var course = await db.Courses.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId, cancellationToken);
        if (course is null) return null;
        await db.Entry(course).ReloadAsync(cancellationToken);
        var enrollment = await db.CourseEnrollments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId && item.CourseEnrollmentId == enrollmentId,
            cancellationToken);
        if (enrollment is null) return null;
        await db.Entry(enrollment).ReloadAsync(cancellationToken);
        if (enrollment.Status == "Cancelled") throw new InvalidOperationException("Die Anmeldung ist bereits storniert.");
        var wasHoldingSpot = ActiveSpotStatuses.Contains(enrollment.Status, StringComparer.Ordinal);
        await CancelEnrollmentInternalAsync(course, enrollment, DateTimeOffset.UtcNow, cancellationToken);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CourseEnrollment", EntityId = enrollmentId, Action = "CourseEnrollmentCancelled",
            ChangeSummary = $"Kursanmeldung für „{course.Title}“ storniert.", OccurredAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            await transaction.DisposeAsync();
        }
        await SendCancellationEmailAsync(course, enrollment, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (wasHoldingSpot) await PromoteWaitlistAsync(course, DateTimeOffset.UtcNow, cancellationToken);
        var responses = await LoadEnrollmentResponsesAsync(course, cancellationToken);
        return responses.FirstOrDefault(item => item.CourseEnrollmentId == enrollmentId);
    }

    /// <summary>Markiert die Kursgebühr einer Anmeldung manuell als bezahlt.</summary>
    public async Task<CourseEnrollmentAdminResponse?> MarkEnrollmentPaidAsync(
        Guid organizationId, Guid actorId, Guid courseId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var course = await db.Courses.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId, cancellationToken);
        if (course is null) return null;
        var enrollment = await db.CourseEnrollments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId && item.CourseEnrollmentId == enrollmentId,
            cancellationToken);
        if (enrollment is null) return null;
        await db.Entry(enrollment).ReloadAsync(cancellationToken);
        await EnsureNotInExportedRunAsync(enrollment, cancellationToken);
        if (enrollment.Status is "Waitlisted" or "Offered" or "PendingConfirmation" ||
            (enrollment.Status == "Cancelled" && enrollment.CancellationFee <= 0))
            throw new InvalidOperationException("Nur bestätigte oder abgerechnete Anmeldungen können als bezahlt markiert werden.");
        var now = DateTimeOffset.UtcNow;
        enrollment.PaymentStatus = "Paid";
        enrollment.PaidAt = now;
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CourseEnrollment", EntityId = enrollmentId, Action = "CourseFeeMarkedPaid",
            ChangeSummary = $"Kursgebühr für „{course.Title}“ manuell als bezahlt erfasst.", OccurredAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        var responses = await LoadEnrollmentResponsesAsync(course, cancellationToken);
        return responses.FirstOrDefault(item => item.CourseEnrollmentId == enrollmentId);
    }

    /// <summary>Exportiert die Teilnehmerliste als Semikolon-getrennte CSV-Datei.</summary>
    public async Task<CourseExportFile?> ExportEnrollmentsAsync(
        Guid organizationId, Guid administratorId, Guid courseId, CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId, cancellationToken);
        if (course is null) return null;
        if (!await CanReadCourseAsync(organizationId, administratorId, courseId, cancellationToken))
            throw new UnauthorizedAccessException("Kein Zugriff auf diesen Kurs.");
        var enrollments = await LoadEnrollmentResponsesAsync(course, cancellationToken);
        var builder = new StringBuilder();
        builder.AppendLine("Name;Firma;E-Mail;Telefon;Anschrift;Zahler;Rechnungsadresse;Preis;Waehrung;Status;Zahlungsstatus;Bezahlt am;Angemeldet am;Antworten");
        foreach (var item in enrollments)
        {
            var answers = string.Join("; ", item.Answers.Select(entry => $"{entry.Key}: {entry.Value}"));
            builder.AppendLine(string.Join(";",
                CsvExport.Escape(item.ParticipantName),
                CsvExport.Escape(item.CompanyName),
                CsvExport.Escape(item.Email),
                CsvExport.Escape(item.Phone),
                CsvExport.Escape(item.Address),
                CsvExport.Escape(item.PayerName),
                CsvExport.Escape(item.PayerInvoiceAddress),
                CsvExport.Escape(item.AmountDue.ToString("0.00", CultureInfo.InvariantCulture)),
                CsvExport.Escape(item.Currency),
                CsvExport.Escape(item.Status),
                CsvExport.Escape(item.PaymentStatus),
                CsvExport.Escape(item.PaidAt?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                CsvExport.Escape(item.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                CsvExport.Escape(answers)));
        }
        var fileName = $"kurs-{course.Title.Replace(' ', '-')}-{courseId.ToString("N")[..8]}.csv";
        return new CourseExportFile(fileName, "text/csv; charset=utf-8", new UTF8Encoding(true).GetBytes(builder.ToString()));
    }

    /// <summary>Versendet eine E-Mail an alle bestätigten Teilnehmenden und protokolliert jeden Versuch.</summary>
    public async Task<CourseEmailResultResponse?> EmailParticipantsAsync(
        Guid organizationId, Guid actorId, Guid courseId, CourseEmailRequest request,
        CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId, cancellationToken);
        if (course is null) return null;
        var subject = request.Subject?.Trim();
        var body = request.Body?.Trim();
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 500)
            throw new ArgumentException("Der Betreff ist erforderlich und darf höchstens 500 Zeichen lang sein.");
        if (string.IsNullOrWhiteSpace(body) || body.Length > 5000)
            throw new ArgumentException("Der Nachrichtentext ist erforderlich und darf höchstens 5.000 Zeichen lang sein.");
        var enrollments = await db.CourseEnrollments.Where(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId && item.Status == "Confirmed")
            .OrderBy(item => item.CreatedAt).ToListAsync(cancellationToken);
        var recipients = new List<string>();
        foreach (var enrollment in enrollments)
        {
            var (_, email) = await GetEnrollmentRecipientAsync(enrollment, cancellationToken);
            if (!string.IsNullOrWhiteSpace(email) && !recipients.Contains(email, StringComparer.OrdinalIgnoreCase))
                recipients.Add(email!);
        }
        var sent = 0;
        var failed = 0;
        foreach (var recipient in recipients)
        {
            var status = await SendCourseEmailAsync(organizationId, recipient, subject, body, courseId, "Course", cancellationToken);
            if (status == "Sent") sent++; else failed++;
        }
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "Course", EntityId = courseId, Action = "CourseParticipantsEmailed",
            ChangeSummary = $"Nachricht „{subject}“ an {recipients.Count} Teilnehmende versendet ({sent} erfolgreich, {failed} fehlgeschlagen).",
            OccurredAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        return new CourseEmailResultResponse(recipients.Count, sent, failed);
    }

    /// <summary>Speichert die Anwesenheit einer Anmeldung bei einem Kurstermin.</summary>
    public async Task<CourseAttendanceResponse?> SetAttendanceAsync(
        Guid organizationId, Guid actorId, Guid courseId, Guid sessionId, Guid enrollmentId, bool attended,
        CancellationToken cancellationToken)
    {
        var valid = await db.CourseSessions.AnyAsync(item => item.OrganizationId == organizationId &&
            item.CourseId == courseId && item.CourseSessionId == sessionId, cancellationToken) &&
            await db.CourseEnrollments.AnyAsync(item => item.OrganizationId == organizationId &&
                item.CourseId == courseId && item.CourseEnrollmentId == enrollmentId, cancellationToken);
        if (!valid) return null;
        var now = DateTimeOffset.UtcNow;
        var attendance = await db.CourseAttendances.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseSessionId == sessionId && item.CourseEnrollmentId == enrollmentId,
            cancellationToken);
        if (attendance is null)
        {
            attendance = new CourseAttendance
            {
                CourseAttendanceId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = courseId,
                CourseSessionId = sessionId, CourseEnrollmentId = enrollmentId, Attended = attended, RecordedAt = now
            };
            db.CourseAttendances.Add(attendance);
        }
        else
        {
            attendance.Attended = attended;
            attendance.RecordedAt = now;
        }
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "CourseAttendance", EntityId = attendance.CourseAttendanceId, Action = "CourseAttendanceRecorded",
            ChangeSummary = attended ? "Teilnahme bestätigt." : "Teilnahme als ausstehend markiert.", OccurredAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        return new CourseAttendanceResponse(attendance.CourseAttendanceId, attendance.CourseSessionId,
            attendance.CourseEnrollmentId, attendance.Attended, attendance.RecordedAt);
    }

    /// <summary>Listet externe Teilnehmende mit ihren Buchungen und optionalem Suchfilter.</summary>
    public async Task<IReadOnlyList<ParticipantResponse>> ListParticipantsAsync(
        Guid organizationId, string? search, CancellationToken cancellationToken)
    {
        var query = db.Participants.AsNoTracking().Where(item => item.OrganizationId == organizationId);
        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLowerInvariant();
        var participants = await query.OrderBy(item => item.LastName).ThenBy(item => item.FirstName)
            .ThenBy(item => item.ParticipantId).ToListAsync(cancellationToken);
        if (term is not null)
            participants = participants.Where(item => ParticipantName(item).ToLowerInvariant().Contains(term, StringComparison.Ordinal) ||
                (!string.IsNullOrWhiteSpace(item.Email) && item.Email.ToLowerInvariant().Contains(term, StringComparison.Ordinal))).ToList();
        var participantIds = participants.Select(item => item.ParticipantId).ToArray();
        var enrollments = await db.CourseEnrollments.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.ParticipantId != null && participantIds.Contains(item.ParticipantId.Value))
            .OrderByDescending(item => item.CreatedAt).ToListAsync(cancellationToken);
        var courseIds = enrollments.Select(item => item.CourseId).Distinct().ToArray();
        var courses = await db.Courses.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && courseIds.Contains(item.CourseId))
            .ToDictionaryAsync(item => item.CourseId, item => item.Title, cancellationToken);
        return participants.Select(participant => new ParticipantResponse(
            participant.ParticipantId,
            ParticipantName(participant),
            participant.CompanyName,
            participant.Email,
            participant.Phone,
            FormatAddress(participant.AddressStreet, participant.AddressPostalCode, participant.AddressCity),
            participant.ContactDeletedAt,
            enrollments.Where(item => item.ParticipantId == participant.ParticipantId).Select(item =>
                new ParticipantBookingResponse(item.CourseEnrollmentId, item.CourseId,
                    courses.TryGetValue(item.CourseId, out var title) ? title : "Unbekannter Kurs",
                    item.Status, item.PriceAtEnrollment, item.Currency, item.PaymentStatus, item.CreatedAt)).ToArray()))
            .ToArray();
    }

    /// <summary>Liefert den veröffentlichten Kurskatalog mit optionalem Kategorie- oder Kursfilter.</summary>
    public async Task<PublicCourseCatalogResponse?> GetPublicCatalogAsync(
        Guid organizationId, string? category, Guid? courseId, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId, cancellationToken);
        if (organization is null) return null;
        var now = DateTimeOffset.UtcNow;
        var query = db.Courses.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.IsPublished);
        if (!string.IsNullOrWhiteSpace(category))
        {
            var normalizedCategory = category.Trim().ToLowerInvariant();
            query = query.Where(item => item.Category != null && item.Category.ToLower() == normalizedCategory);
        }
        if (courseId is not null) query = query.Where(item => item.CourseId == courseId.Value);
        var courses = await query.ToListAsync(cancellationToken);
        var result = new List<PublicCourseResponse>();
        foreach (var course in courses)
        {
            var sessions = await LoadSessionsAsync(organizationId, course.CourseId, cancellationToken);
            if (sessions.Count == 0 || sessions.Max(item => item.EndsAt) <= now) continue;
            var active = await CountActiveSpotsAsync(organizationId, course.CourseId, cancellationToken);
            result.Add(new PublicCourseResponse(
                course.CourseId, course.Title, course.Description, course.Category,
                await LoadLocationNameAsync(organizationId, course.LocationId, course.LocationText, cancellationToken),
                course.MemberPrice, course.ExternalPrice, course.Currency, course.RegistrationDeadline,
                course.MinParticipants, course.MaxParticipants, Math.Max(0, course.MaxParticipants - active),
                course.RegistrationDeadline > now, course.IsMembersOnly, sessions, ReadFormFields(course.FormFields)));
        }
        return new PublicCourseCatalogResponse(
            organization.OrganizationId, organization.Name,
            ReadCourseMemberPortalUrl(organization) ?? "/?mitgliederbereich=1",
            result.OrderBy(item => item.Sessions.Min(session => session.StartsAt)).ThenBy(item => item.Title).ToArray());
    }

    /// <summary>Nimmt eine externe Anmeldung an, prüft Pflichtangaben und versendet das Double-Opt-in.</summary>
    public async Task<PublicCourseEnrollmentResponse?> SubmitPublicEnrollmentAsync(
        Guid organizationId, PublicCourseEnrollmentRequest request, string? fallbackBaseUrl,
        CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var course = await db.Courses.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == request.CourseId && item.IsPublished,
            cancellationToken);
        if (course is null) return null;
        await db.Entry(course).ReloadAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (course.IsMembersOnly)
            throw new ArgumentException("Dieser Kurs ist nur für Mitglieder buchbar.");
        if (course.RegistrationDeadline <= now)
            throw new ArgumentException("Die Anmeldefrist für diesen Kurs ist abgelaufen.");
        var sessions = await LoadSessionsAsync(organizationId, course.CourseId, cancellationToken);
        if (sessions.Count == 0 || sessions.Max(item => item.EndsAt) <= now)
            throw new ArgumentException("Der Kurs ist bereits beendet.");
        var firstName = Clean(request.FirstName, 100, "Vorname");
        var lastName = Clean(request.LastName, 100, "Nachname");
        var companyName = Clean(request.CompanyName, 200, "Firma");
        if ((string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName)) && string.IsNullOrWhiteSpace(companyName))
            throw new ArgumentException("Bitte geben Sie Vor- und Nachnamen oder eine Firma an.");
        var email = Clean(request.Email, 320, "E-Mail-Adresse");
        if (string.IsNullOrWhiteSpace(email) || !IsValidEmail(email))
            throw new ArgumentException("Bitte geben Sie eine gültige E-Mail-Adresse an.");
        var phone = Clean(request.Phone, 100, "Telefon");
        var street = Clean(request.Street, 500, "Straße");
        var city = Clean(request.City, 200, "Ort");
        var postalCode = Clean(request.PostalCode, 20, "Postleitzahl");
        var answers = NormalizeAnswers(course.FormFields, request.Answers);
        var displayName = !string.IsNullOrWhiteSpace(companyName) && string.IsNullOrWhiteSpace(firstName) && string.IsNullOrWhiteSpace(lastName)
            ? companyName! : string.Join(" ", new[] { firstName, lastName }.Where(value => !string.IsNullOrWhiteSpace(value)));
        var participantAddress = FormatAddress(street, postalCode, city);
        string payerName = displayName;
        string? payerEmail = email;
        string payerAddress = participantAddress ?? "";
        if (!request.PayerIsParticipant)
        {
            payerName = Clean(request.PayerName, 200, "Zahlername") ?? "";
            if (string.IsNullOrWhiteSpace(payerName))
                throw new ArgumentException("Bitte geben Sie den Namen des Zahlers an.");
            payerEmail = Clean(request.PayerEmail, 320, "E-Mail des Zahlers");
            if (!string.IsNullOrWhiteSpace(payerEmail) && !IsValidEmail(payerEmail))
                throw new ArgumentException("Die E-Mail-Adresse des Zahlers ist ungültig.");
            payerAddress = Clean(request.PayerInvoiceAddress, 1000, "Rechnungsadresse") ?? "";
            if (string.IsNullOrWhiteSpace(payerAddress))
                throw new ArgumentException("Bitte geben Sie die Rechnungsadresse des Zahlers an.");
        }
        var iban = SepaDirectDebitXmlBuilder.NormalizeIban(request.PayerIban ?? "");
        var accountHolder = Clean(request.PayerAccountHolder, 200, "Kontoinhaber");
        var bic = Clean(request.PayerBic, 11, "BIC")?.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(iban) || !DfbNetPaymentImporter.IsValidIban(iban))
            throw new ArgumentException("Für die SEPA-Verbindung ist eine gültige IBAN erforderlich.");
        if (string.IsNullOrWhiteSpace(accountHolder))
            throw new ArgumentException("Für die SEPA-Verbindung ist der Kontoinhaber erforderlich.");
        if (!request.PayerMandateConsent)
            throw new ArgumentException("Bitte erteilen Sie die Zustimmung zum SEPA-Lastschriftmandat.");
        if (bic is not null && !IsValidBic(bic))
            throw new ArgumentException("Der BIC ist ungültig.");
        var participant = new Participant
        {
            ParticipantId = Guid.NewGuid(), OrganizationId = organizationId,
            FirstName = firstName, LastName = lastName, CompanyName = companyName,
            Email = email, Phone = phone, AddressStreet = street, AddressCity = city,
            AddressPostalCode = postalCode, CreatedAt = now
        };
        db.Participants.Add(participant);
        var enrollment = new CourseEnrollment
        {
            CourseEnrollmentId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
            ParticipantId = participant.ParticipantId, Status = "Waitlisted",
            PriceAtEnrollment = course.ExternalPrice, CancellationFee = 0, Currency = course.Currency,
            PayerName = payerName, PayerEmail = payerEmail, PayerInvoiceAddress = payerAddress,
            PayerIban = iban, PayerAccountHolder = accountHolder, PayerBic = bic,
            PayerMandateReference = $"CRS-{participant.ParticipantId.ToString("N")[..10].ToUpperInvariant()}",
            PayerMandateGrantedAt = DateOnly.FromDateTime(now.UtcDateTime),
            Answers = JsonSerializer.Serialize(answers), PaymentStatus = "Open", CreatedAt = now
        };
        var active = await CountActiveSpotsAsync(organizationId, course.CourseId, cancellationToken);
        string confirmationStatus;
        var waiting = await db.CourseWaitlistEntries.AnyAsync(item => item.OrganizationId == organizationId &&
            item.CourseId == course.CourseId && item.Status == "Waiting", cancellationToken);
        if (active < course.MaxParticipants && !waiting)
        {
            var (rawToken, hash) = CreateToken();
            enrollment.Status = "PendingConfirmation";
            enrollment.ConfirmationTokenHash = hash;
            enrollment.ConfirmationTokenExpiresAt = now.AddHours(1);
            var baseUrl = await ResolvePublicBaseUrlAsync(organizationId, fallbackBaseUrl, cancellationToken);
            var link = $"{baseUrl}/?kursbestaetigung={Uri.EscapeDataString(rawToken)}";
            var defaultBody = $"Guten Tag {displayName},\r\n\r\nbitte bestätigen Sie Ihre Anmeldung für den Kurs „{course.Title}“.\r\n" +
                $"Der Link ist eine Stunde gültig: {link}\r\n\r\nMit freundlichen Grüßen\r\n{await OrganizationNameAsync(organizationId, cancellationToken)}";
            var values = await CreateCourseValuesAsync(organizationId, firstName, lastName, companyName, null, email,
                displayName, course.Title, cancellationToken);
            values["Link"] = link;
            db.CourseEnrollments.Add(enrollment);
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
            }
            confirmationStatus = await SendCourseNotificationEmailAsync(organizationId, "CourseConfirmationRequest",
                values, email!, "Bitte bestätigen Sie Ihre Kursanmeldung", defaultBody,
                enrollment.CourseEnrollmentId, "CourseEnrollment", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return new PublicCourseEnrollmentResponse(enrollment.CourseEnrollmentId, enrollment.Status,
                "Bitte bestätigen Sie Ihre Anmeldung über den Link in der E-Mail. Der Platz ist eine Stunde reserviert.",
                enrollment.ConfirmationTokenExpiresAt, confirmationStatus);
        }
        enrollment.Status = "Waitlisted";
        db.CourseEnrollments.Add(enrollment);
        db.CourseWaitlistEntries.Add(new CourseWaitlistEntry
        {
            CourseWaitlistEntryId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
            CourseEnrollmentId = enrollment.CourseEnrollmentId, Status = "Waiting", CreatedAt = now
        });
        var waitlistBody = $"Guten Tag {displayName},\r\n\r\n der Kurs „{course.Title}“ ist derzeit ausgebucht. " +
            "Sie wurden auf die Warteliste aufgenommen und erhalten eine Nachricht, sobald ein Platz frei wird.\r\n\r\n" +
            $"Mit freundlichen Grüßen\r\n{await OrganizationNameAsync(organizationId, cancellationToken)}";
        var waitlistValues = await CreateCourseValuesAsync(organizationId, firstName, lastName, companyName, null, email,
            displayName, course.Title, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            await transaction.DisposeAsync();
        }
        confirmationStatus = await SendCourseNotificationEmailAsync(organizationId, "CourseWaitlistRegistration",
            waitlistValues, email!, "Kursanmeldung auf der Warteliste", waitlistBody,
            enrollment.CourseEnrollmentId, "CourseEnrollment", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return new PublicCourseEnrollmentResponse(enrollment.CourseEnrollmentId, enrollment.Status,
            "Der Kurs ist ausgebucht. Die Anmeldung wurde vorgemerkt.", null, confirmationStatus);
    }

    /// <summary>Bestätigt eine öffentliche Anmeldung oder einen angebotenen Nachrückplatz über das Token.</summary>
    public async Task<PublicCourseConfirmationResponse?> ConfirmPublicEnrollmentAsync(
        string token, CancellationToken cancellationToken)
    {
        var raw = token?.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var hash = HashToken(raw);
        var organizationId = await db.CourseEnrollments.AsNoTracking().Where(item => item.ConfirmationTokenHash == hash)
            .Select(item => (Guid?)item.OrganizationId).SingleOrDefaultAsync(cancellationToken);
        if (organizationId is null) return null;
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId.Value, cancellationToken);
        var enrollment = await db.CourseEnrollments.SingleOrDefaultAsync(item =>
            item.ConfirmationTokenHash == hash, cancellationToken);
        if (enrollment is null) return null;
        await db.Entry(enrollment).ReloadAsync(cancellationToken);
        var course = await db.Courses.AsNoTracking().SingleAsync(item => item.CourseId == enrollment.CourseId, cancellationToken);
        var organizationName = await OrganizationNameAsync(enrollment.OrganizationId, cancellationToken);
        if (enrollment.Status == "Confirmed")
            return new PublicCourseConfirmationResponse(true, "Confirmed", "Die Anmeldung ist bereits bestätigt.", course.Title, organizationName);
        if (enrollment.Status is not ("PendingConfirmation" or "Offered"))
            return new PublicCourseConfirmationResponse(false, enrollment.Status, "Diese Anmeldung ist nicht mehr aktiv.", course.Title, organizationName);
        var now = DateTimeOffset.UtcNow;
        if (enrollment.ConfirmationTokenExpiresAt is null || enrollment.ConfirmationTokenExpiresAt <= now)
        {
            var heldSpot = ActiveSpotStatuses.Contains(enrollment.Status, StringComparer.Ordinal);
            enrollment.Status = "Cancelled";
            enrollment.CancelledAt = now;
            enrollment.PaymentStatus = "Cancelled";
            enrollment.ConfirmationTokenHash = null;
            enrollment.ConfirmationTokenExpiresAt = null;
            var entry = await db.CourseWaitlistEntries.SingleOrDefaultAsync(item =>
                item.CourseEnrollmentId == enrollment.CourseEnrollmentId, cancellationToken);
            if (entry is not null) entry.Status = "Expired";
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
            }
            if (heldSpot)
            {
                var trackedCourse = await db.Courses.SingleAsync(item => item.CourseId == enrollment.CourseId, cancellationToken);
                await PromoteWaitlistAsync(trackedCourse, now, cancellationToken);
            }
            return new PublicCourseConfirmationResponse(false, "Expired",
                "Der Bestätigungslink ist abgelaufen. Der reservierte Platz wurde freigegeben.", course.Title, organizationName);
        }
        return await ConfirmEnrollmentAsync(enrollment, course, now, organizationName, transaction, cancellationToken);
    }

    /// <summary>Listet buchbare veröffentlichte Kurse für die Mitglieder-App.</summary>
    public async Task<IReadOnlyList<MemberAvailableCourseResponse>> GetMemberCoursesAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, _) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var courses = await db.Courses.AsNoTracking().Where(item =>
            item.OrganizationId == account.OrganizationId && item.IsPublished).ToListAsync(cancellationToken);
        var result = new List<MemberAvailableCourseResponse>();
        foreach (var course in courses)
        {
            var sessions = await LoadSessionsAsync(account.OrganizationId, course.CourseId, cancellationToken);
            if (sessions.Count == 0 || sessions.Max(item => item.EndsAt) <= now) continue;
            var active = await CountActiveSpotsAsync(account.OrganizationId, course.CourseId, cancellationToken);
            result.Add(new MemberAvailableCourseResponse(
                course.CourseId, course.Title, course.Description, course.Category,
                await LoadLocationNameAsync(account.OrganizationId, course.LocationId, course.LocationText, cancellationToken),
                course.MemberPrice, course.ExternalPrice, course.Currency, course.RegistrationDeadline,
                course.MinParticipants, course.MaxParticipants, Math.Max(0, course.MaxParticipants - active),
                course.RegistrationDeadline > now, sessions, ReadFormFields(course.FormFields)));
        }
        return result.OrderBy(item => item.Sessions.Min(session => session.StartsAt)).ThenBy(item => item.Title).ToArray();
    }

    /// <summary>Liefert die auswählbaren Personen der Zahlergemeinschaft des Mitglieds nach dem Zahlungsbezug.</summary>
    public async Task<IReadOnlyList<MemberPayerGroupMemberResponse>> GetMemberPayerGroupAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, _) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var groupIds = await LoadPayerGroupMemberIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        var members = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == account.OrganizationId &&
                           groupIds.Contains(item.MemberId) && !item.IsDeleted)
            .ToListAsync(cancellationToken);
        return members
            .Select(item => new MemberPayerGroupMemberResponse(item.MemberId, MemberName(item),
                item.MemberNumber?.ToString(CultureInfo.InvariantCulture)))
            .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    /// <summary>Liefert alle Kursbuchungen des Mitglieds und die Buchungen für Personen seiner Zahlergemeinschaft.</summary>
    public async Task<IReadOnlyList<MemberCourseEnrollmentResponse>> GetMemberEnrollmentsAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, _) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var groupIds = await LoadPayerGroupMemberIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        var enrollments = await db.CourseEnrollments.AsNoTracking().Where(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId != null &&
            groupIds.Contains(item.MemberId.Value))
            .OrderByDescending(item => item.CreatedAt).ToListAsync(cancellationToken);
        var result = new List<MemberCourseEnrollmentResponse>(enrollments.Count);
        foreach (var enrollment in enrollments)
            result.Add(await BuildMemberEnrollmentResponseAsync(enrollment, account.MemberId, cancellationToken));
        return result;
    }

    /// <summary>Bucht einen Kurs für das angemeldete Mitglied selbst oder eine Person seiner Zahlergemeinschaft zum Mitgliederpreis.</summary>
    public async Task<MemberCourseEnrollmentResponse> EnrollMemberAsync(
        Guid memberAccountId, MemberCourseEnrollmentRequest request, CancellationToken cancellationToken)
    {
        var (account, member) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, account.OrganizationId, cancellationToken);
        var course = await db.Courses.SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.CourseId == request.CourseId && item.IsPublished,
            cancellationToken);
        if (course is null) throw new ArgumentException("Der gewählte Kurs ist nicht verfügbar.");
        await db.Entry(course).ReloadAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (course.RegistrationDeadline <= now)
            throw new ArgumentException("Die Anmeldefrist für diesen Kurs ist abgelaufen.");
        var sessions = await LoadSessionsAsync(account.OrganizationId, course.CourseId, cancellationToken);
        if (sessions.Count == 0 || sessions.Max(item => item.EndsAt) <= now)
            throw new ArgumentException("Der Kurs ist bereits beendet.");
        var groupIds = await LoadPayerGroupMemberIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        var targetMemberId = request.TargetMemberId ?? member.MemberId;
        if (targetMemberId != member.MemberId && !groupIds.Contains(targetMemberId))
            throw new ArgumentException("Die gewählte Person gehört nicht zu Ihrer Zahlergemeinschaft.");
        var targetMember = targetMemberId == member.MemberId
            ? member
            : await db.Members.SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
                item.MemberId == targetMemberId && !item.IsDeleted, cancellationToken);
        if (targetMember is null)
            throw new ArgumentException("Die gewählte Person ist nicht mehr verfügbar.");
        if (await db.CourseEnrollments.AnyAsync(item => item.OrganizationId == account.OrganizationId &&
                item.CourseId == course.CourseId && item.MemberId == targetMember.MemberId &&
                (item.Status == "Confirmed" || item.Status == "PendingConfirmation" ||
                 item.Status == "Waitlisted" || item.Status == "Offered"), cancellationToken))
            throw new ArgumentException(targetMemberId == member.MemberId
                ? "Sie sind für diesen Kurs bereits angemeldet oder auf der Warteliste."
                : "Die gewählte Person ist für diesen Kurs bereits angemeldet oder auf der Warteliste.");
        var answers = NormalizeAnswers(course.FormFields, request.Answers);
        var payerAssignment = await db.ContributionPayerAssignments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId == targetMember.MemberId, cancellationToken);
        Guid? payerMemberId = targetMember.MemberId;
        var payerName = MemberName(targetMember);
        var payerEmail = targetMember.PrimaryEmail;
        if (payerAssignment?.PayerMemberId is { } assignedPayerMemberId)
        {
            payerMemberId = assignedPayerMemberId;
            var payerMember = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == account.OrganizationId && item.MemberId == assignedPayerMemberId, cancellationToken);
            if (payerMember is not null)
            {
                payerName = MemberName(payerMember);
                payerEmail = payerMember.PrimaryEmail ?? payerEmail;
            }
        }
        else if (payerAssignment?.ExternalPayerId is { } externalPayerId)
        {
            payerMemberId = null;
            var externalPayer = await db.ExternalPayers.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == account.OrganizationId && item.ExternalPayerId == externalPayerId, cancellationToken);
            if (externalPayer is not null)
            {
                payerName = externalPayer.Name;
                payerEmail = externalPayer.Email ?? payerEmail;
            }
        }
        var enrollment = new CourseEnrollment
        {
            CourseEnrollmentId = Guid.NewGuid(), OrganizationId = account.OrganizationId, CourseId = course.CourseId,
            MemberId = targetMember.MemberId, PriceAtEnrollment = course.MemberPrice, CancellationFee = 0,
            Currency = course.Currency, PayerMemberId = payerMemberId, PayerName = payerName,
            PayerEmail = payerEmail,
            PayerInvoiceAddress = FormatAddress(targetMember.Address?.Street, targetMember.Address?.PostalCode, targetMember.Address?.City),
            Answers = JsonSerializer.Serialize(answers), PaymentStatus = "Open", CreatedAt = now
        };
        var active = await CountActiveSpotsAsync(account.OrganizationId, course.CourseId, cancellationToken);
        var waiting = await db.CourseWaitlistEntries.AnyAsync(item => item.OrganizationId == account.OrganizationId &&
            item.CourseId == course.CourseId && item.Status == "Waiting", cancellationToken);
        if (active < course.MaxParticipants && !waiting)
        {
            enrollment.Status = "Confirmed";
            enrollment.ConfirmedAt = now;
        }
        else
        {
            enrollment.Status = "Waitlisted";
            db.CourseWaitlistEntries.Add(new CourseWaitlistEntry
            {
                CourseWaitlistEntryId = Guid.NewGuid(), OrganizationId = account.OrganizationId,
                CourseId = course.CourseId, CourseEnrollmentId = enrollment.CourseEnrollmentId,
                Status = "Waiting", CreatedAt = now
            });
        }
        db.CourseEnrollments.Add(enrollment);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            await transaction.DisposeAsync();
        }
        if (!string.IsNullOrWhiteSpace(targetMember.PrimaryEmail))
        {
            var organizationName = await OrganizationNameAsync(account.OrganizationId, cancellationToken);
            var values = NotificationPlaceholderValues.Create(organizationName, targetMember.PrimaryEmail);
            NotificationPlaceholderValues.SetMember(values, targetMember);
            values["Kurs"] = course.Title;
            if (enrollment.Status == "Confirmed")
            {
                var fee = FormatMoney(course.MemberPrice, course.Currency);
                values["Kursgebühr"] = fee;
                var body = $"Guten Tag {MemberName(targetMember)},\r\n\r\nIhre Anmeldung für den Kurs „{course.Title}“ ist bestätigt.\r\n" +
                    $"Teilnahmegebühr: {fee}\r\n\r\n{organizationName}";
                await SendCourseNotificationEmailAsync(account.OrganizationId, "CourseRegistrationConfirmed", values,
                    targetMember.PrimaryEmail, "Kursanmeldung bestätigt", body,
                    enrollment.CourseEnrollmentId, "CourseEnrollment", cancellationToken);
            }
            else
            {
                var body = $"Guten Tag {MemberName(targetMember)},\r\n\r\n der Kurs „{course.Title}“ ist ausgebucht. Sie stehen auf der Warteliste.\r\n\r\n" +
                    $"{organizationName}";
                await SendCourseNotificationEmailAsync(account.OrganizationId, "CourseWaitlistRegistration", values,
                    targetMember.PrimaryEmail, "Kursanmeldung auf der Warteliste", body,
                    enrollment.CourseEnrollmentId, "CourseEnrollment", cancellationToken);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return await BuildMemberEnrollmentResponseAsync(enrollment, account.MemberId, cancellationToken);
    }

    /// <summary>Storniert eine eigene Buchung oder eine Buchung für eine Person der Zahlergemeinschaft und berechnet den Stornobetrag nur für bestätigte Plätze.</summary>
    public async Task<MemberCourseEnrollmentResponse?> CancelMemberEnrollmentAsync(
        Guid memberAccountId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        var (account, _) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, account.OrganizationId, cancellationToken);
        var groupIds = await LoadPayerGroupMemberIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        var enrollment = await db.CourseEnrollments.SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId != null &&
            groupIds.Contains(item.MemberId.Value) &&
            item.CourseEnrollmentId == enrollmentId, cancellationToken);
        if (enrollment is null) return null;
        await db.Entry(enrollment).ReloadAsync(cancellationToken);
        if (enrollment.Status == "Cancelled") throw new InvalidOperationException("Die Buchung ist bereits storniert.");
        var course = await db.Courses.SingleAsync(item => item.CourseId == enrollment.CourseId, cancellationToken);
        await db.Entry(course).ReloadAsync(cancellationToken);
        var wasHoldingSpot = ActiveSpotStatuses.Contains(enrollment.Status, StringComparer.Ordinal);
        await CancelEnrollmentInternalAsync(course, enrollment, DateTimeOffset.UtcNow, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            await transaction.DisposeAsync();
        }
        await SendCancellationEmailAsync(course, enrollment, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (wasHoldingSpot) await PromoteWaitlistAsync(course, DateTimeOffset.UtcNow, cancellationToken);
        return await BuildMemberEnrollmentResponseAsync(enrollment, account.MemberId, cancellationToken);
    }

    /// <summary>Bestätigt einen nachgerückten Platz innerhalb der 24-Stunden-Frist.</summary>
    public async Task<MemberCourseEnrollmentResponse?> ConfirmMemberOfferedPlaceAsync(
        Guid memberAccountId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        var (account, _) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, account.OrganizationId, cancellationToken);
        var groupIds = await LoadPayerGroupMemberIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        var enrollment = await db.CourseEnrollments.SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId != null &&
            groupIds.Contains(item.MemberId.Value) &&
            item.CourseEnrollmentId == enrollmentId, cancellationToken);
        if (enrollment is null) return null;
        await db.Entry(enrollment).ReloadAsync(cancellationToken);
        if (enrollment.Status == "Confirmed") return await BuildMemberEnrollmentResponseAsync(enrollment, account.MemberId, cancellationToken);
        if (enrollment.Status != "Offered")
            throw new InvalidOperationException("Für diese Buchung liegt kein zu bestätigender Platz vor.");
        var now = DateTimeOffset.UtcNow;
        var course = await db.Courses.AsNoTracking().SingleAsync(item => item.CourseId == enrollment.CourseId, cancellationToken);
        var organizationName = await OrganizationNameAsync(account.OrganizationId, cancellationToken);
        if (enrollment.OfferExpiresAt is not null && enrollment.OfferExpiresAt <= now)
        {
            enrollment.Status = "Cancelled";
            enrollment.CancelledAt = now;
            enrollment.PaymentStatus = "Cancelled";
            enrollment.ConfirmationTokenHash = null;
            enrollment.ConfirmationTokenExpiresAt = null;
            var entry = await db.CourseWaitlistEntries.SingleOrDefaultAsync(item =>
                item.CourseEnrollmentId == enrollment.CourseEnrollmentId, cancellationToken);
            if (entry is not null) entry.Status = "Expired";
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
            }
            await PromoteWaitlistAsync(course, now, cancellationToken);
            throw new InvalidOperationException("Die Frist zum Bestätigen des Platzes ist abgelaufen.");
        }
        await ConfirmEnrollmentAsync(enrollment, course, now, organizationName, transaction, cancellationToken);
        return await BuildMemberEnrollmentResponseAsync(enrollment, account.MemberId, cancellationToken);
    }

    /// <summary>Verarbeitet abgelaufene Reservierungen, Nachrückfristen und die Kontaktlöschung nach Kursende.</summary>
    public async Task<int> ProcessBackgroundAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var changes = 0;
        var coursesToPromote = new HashSet<Guid>();
        var organizations = await db.CourseEnrollments.AsNoTracking()
            .Where(item => item.Status == "PendingConfirmation" || item.Status == "Offered")
            .Select(item => item.OrganizationId).Distinct().ToListAsync(cancellationToken);
        foreach (var organizationId in organizations)
        {
            await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
            var expired = await db.CourseEnrollments.Where(item => item.OrganizationId == organizationId &&
                ((item.Status == "PendingConfirmation" &&
                  ((item.ConfirmationTokenExpiresAt != null && item.ConfirmationTokenExpiresAt <= now) ||
                   (item.ConfirmationTokenExpiresAt == null && item.CreatedAt <= now.AddHours(-1)))) ||
                 (item.Status == "Offered" && item.OfferExpiresAt != null && item.OfferExpiresAt <= now)))
                .ToListAsync(cancellationToken);
            foreach (var enrollment in expired)
            {
                await db.Entry(enrollment).ReloadAsync(cancellationToken);
                enrollment.Status = "Cancelled";
                enrollment.CancelledAt = now;
                enrollment.PaymentStatus = "Cancelled";
                enrollment.ConfirmationTokenHash = null;
                enrollment.ConfirmationTokenExpiresAt = null;
                var entry = await db.CourseWaitlistEntries.SingleOrDefaultAsync(item =>
                    item.CourseEnrollmentId == enrollment.CourseEnrollmentId, cancellationToken);
                if (entry is not null) entry.Status = "Expired";
                coursesToPromote.Add(enrollment.CourseId);
                changes++;
            }
            if (expired.Count > 0) await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        var waitingCourseIds = await db.CourseWaitlistEntries.AsNoTracking()
            .Where(item => item.Status == "Waiting").Select(item => item.CourseId).Distinct().ToListAsync(cancellationToken);
        coursesToPromote.UnionWith(waitingCourseIds);
        foreach (var courseId in coursesToPromote)
        {
            var course = await db.Courses.SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
            if (course is null) continue;
            var sessions = await LoadSessionsAsync(course.OrganizationId, courseId, cancellationToken);
            if (sessions.Count > 0 && sessions.Max(item => item.EndsAt) > now)
                await PromoteWaitlistAsync(course, now, cancellationToken);
        }
        var endedCourses = await db.CourseSessions.AsNoTracking()
            .GroupBy(item => new { item.OrganizationId, item.CourseId })
            .Select(group => new { group.Key.OrganizationId, group.Key.CourseId, EndsAt = group.Max(item => item.EndsAt) })
            .ToListAsync(cancellationToken);
        var endedCourseIds = endedCourses.Where(item => item.EndsAt <= now).Select(item => item.CourseId).ToArray();
        if (endedCourseIds.Length > 0)
        {
            var endedCoursesInfo = await db.Courses.AsNoTracking().Where(item => endedCourseIds.Contains(item.CourseId))
                .Select(item => new { item.CourseId, item.RequiresParticipationProof }).ToListAsync(cancellationToken);
            var participantsToClean = await db.Participants.Where(participant =>
                    participant.ContactDeletedAt == null &&
                    db.CourseEnrollments.Any(enrollment => enrollment.OrganizationId == participant.OrganizationId &&
                        enrollment.ParticipantId == participant.ParticipantId && endedCourseIds.Contains(enrollment.CourseId)))
                .ToListAsync(cancellationToken);
            foreach (var participant in participantsToClean)
            {
                var participantCourseIds = await db.CourseEnrollments.AsNoTracking().Where(item =>
                        item.OrganizationId == participant.OrganizationId && item.ParticipantId == participant.ParticipantId &&
                        item.Status != "Cancelled")
                    .Select(item => item.CourseId).Distinct().ToListAsync(cancellationToken);
                // Solange eine Person noch in einem nicht beendeten Kurs angemeldet ist, bleiben ihre Kontaktdaten erhalten.
                if (participantCourseIds.Any(courseId => !endedCourseIds.Contains(courseId))) continue;
                var requiresProof = endedCoursesInfo.Any(course =>
                    participantCourseIds.Contains(course.CourseId) && course.RequiresParticipationProof);
                var enrollments = await db.CourseEnrollments.Where(item =>
                    item.OrganizationId == participant.OrganizationId && item.ParticipantId == participant.ParticipantId)
                    .ToListAsync(cancellationToken);
                foreach (var enrollment in enrollments)
                {
                    if (string.Equals(enrollment.PayerEmail, participant.Email, StringComparison.OrdinalIgnoreCase))
                        enrollment.PayerEmail = null;
                }
                participant.ContactDeletedAt = now;
                participant.Email = null;
                participant.Phone = null;
                participant.AddressStreet = null;
                participant.AddressCity = null;
                participant.AddressPostalCode = null;
                if (!requiresProof)
                {
                    participant.FirstName = null;
                    participant.LastName = null;
                    participant.CompanyName = null;
                }
                changes++;
            }
        }
        if (changes > 0) await db.SaveChangesAsync(cancellationToken);
        return changes;
    }

    /// <summary>Prüft Kurszugriff über globale Leserechte oder die Zuordnung als Kursleitung.</summary>
    private async Task<bool> CanReadCourseAsync(
        Guid organizationId, Guid administratorId, Guid courseId, CancellationToken cancellationToken)
    {
        var permissions = await EffectivePermissions.GetAsync(db, organizationId, administratorId, cancellationToken);
        if (permissions.Contains("courses.read") || permissions.Contains("courses.write")) return true;
        return await db.CourseLeaderAssignments.AsNoTracking().AnyAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId && item.AdministratorId == administratorId,
            cancellationToken);
    }

    /// <summary>Validiert und übernimmt die Felder einer Kurs-Anfrage einschließlich Terminen und Zusatzfragen.</summary>
    private async Task ApplyCourseRequestAsync(
        Guid organizationId, Course course, CourseRequest request, bool isCreate, CancellationToken cancellationToken)
    {
        if (request.Title is not null)
        {
            var title = request.Title.Trim();
            if (title.Length is 0 or > 200) throw new ArgumentException("Der Kurstitel ist erforderlich und darf höchstens 200 Zeichen lang sein.");
            course.Title = title;
        }
        if (isCreate && course.Title.Length == 0) throw new ArgumentException("Der Kurstitel ist erforderlich.");
        if (request.Description is not null)
        {
            var description = request.Description.Trim();
            if (description.Length > 5000) throw new ArgumentException("Die Beschreibung darf höchstens 5.000 Zeichen lang sein.");
            course.Description = description.Length == 0 ? null : description;
        }
        if (request.Category is not null)
        {
            var category = request.Category.Trim();
            if (category.Length > 100) throw new ArgumentException("Die Kategorie darf höchstens 100 Zeichen lang sein.");
            course.Category = category.Length == 0 ? null : category;
        }
        if (request.LocationName is not null)
        {
            var (locationId, locationText) = await ResolveLocationAsync(
                organizationId, request.LocationName, cancellationToken);
            course.LocationId = locationId;
            course.LocationText = locationText;
        }
        else if (request.LocationId is { } locationId)
        {
            if (!await db.Locations.AnyAsync(item => item.OrganizationId == organizationId && item.LocationId == locationId, cancellationToken))
                throw new ArgumentException("Der gewählte Ort ist ungültig.");
            course.LocationId = locationId;
            course.LocationText = null;
        }
        if (request.LeaderName is not null)
        {
            var leaderName = request.LeaderName.Trim();
            if (leaderName.Length > 200)
                throw new ArgumentException("Der Name der Kursleitung darf höchstens 200 Zeichen lang sein.");
            course.LeaderName = leaderName.Length == 0 ? null : leaderName;
        }
        if (request.MemberPrice is { } memberPrice)
        {
            if (memberPrice < 0) throw new ArgumentException("Der Mitgliederpreis darf nicht negativ sein.");
            course.MemberPrice = memberPrice;
        }
        if (request.ExternalPrice is { } externalPrice)
        {
            if (externalPrice < 0) throw new ArgumentException("Der Externenpreis darf nicht negativ sein.");
            course.ExternalPrice = externalPrice;
        }
        if (isCreate && (request.MemberPrice is null || request.ExternalPrice is null))
            throw new ArgumentException("Mitgliederpreis und Externenpreis sind erforderlich.");
        if (request.Currency is not null)
        {
            var currency = request.Currency.Trim().ToUpperInvariant();
            if (currency.Length != 3) throw new ArgumentException("Die Währung muss aus drei Buchstaben bestehen.");
            course.Currency = currency;
        }
        if (request.MinParticipants is { } min)
        {
            if (min < 0) throw new ArgumentException("Die Mindestteilnehmerzahl darf nicht negativ sein.");
            course.MinParticipants = min;
        }
        if (request.MaxParticipants is { } max)
        {
            if (max < 1) throw new ArgumentException("Die Höchstteilnehmerzahl muss mindestens 1 betragen.");
            course.MaxParticipants = max;
        }
        if (isCreate && request.MaxParticipants is null) throw new ArgumentException("Die Höchstteilnehmerzahl ist erforderlich.");
        if (course.MinParticipants > course.MaxParticipants)
            throw new ArgumentException("Die Mindestteilnehmerzahl darf die Höchstteilnehmerzahl nicht überschreiten.");
        if (request.RegistrationDeadline is { } deadline)
        {
            if (deadline == default) throw new ArgumentException("Die Anmeldefrist ist ungültig.");
            course.RegistrationDeadline = deadline;
        }
        if (isCreate && request.RegistrationDeadline is null) throw new ArgumentException("Die Anmeldefrist ist erforderlich.");
        if (request.CancellationFee is { } fee)
        {
            if (fee < 0) throw new ArgumentException("Der Stornobetrag darf nicht negativ sein.");
            course.CancellationFee = fee;
        }
        if (request.RequiresParticipationProof is { } proof) course.RequiresParticipationProof = proof;
        if (request.IsMembersOnly is { } membersOnly) course.IsMembersOnly = membersOnly;
        if (isCreate && (request.Sessions is null || request.Sessions.Count == 0))
            throw new ArgumentException("Bitte legen Sie mindestens einen Kurstermin an.");
        if (request.Sessions is not null)
            await ApplySessionsAsync(organizationId, course, request.Sessions, cancellationToken);
        if (request.IsPublished is { } published)
        {
            if (published)
            {
                var sessionCount = request.Sessions?.Count ?? await db.CourseSessions.CountAsync(item =>
                    item.OrganizationId == organizationId && item.CourseId == course.CourseId, cancellationToken);
                if (sessionCount == 0) throw new ArgumentException("Ein veröffentlichter Kurs benötigt mindestens einen Termin.");
            }
            course.IsPublished = published;
        }
        if (request.LeaderAdministratorIds is not null)
        {
            var ids = request.LeaderAdministratorIds.Where(id => id != Guid.Empty).Distinct().ToArray();
            if (ids.Length > 0)
            {
                var validCount = await db.Users.CountAsync(item => item.OrganizationId == organizationId &&
                    item.Status != "Deleted" && ids.Contains(item.Id), cancellationToken);
                if (validCount != ids.Length) throw new ArgumentException("Eine gewählte Kursleitung ist ungültig.");
            }
            var existing = await db.CourseLeaderAssignments.Where(item =>
                item.OrganizationId == organizationId && item.CourseId == course.CourseId).ToListAsync(cancellationToken);
            db.CourseLeaderAssignments.RemoveRange(existing);
            foreach (var id in ids)
                db.CourseLeaderAssignments.Add(new CourseLeaderAssignment
                {
                    CourseLeaderAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                    CourseId = course.CourseId, AdministratorId = id
                });
        }
        if (request.FormFields is not null)
            course.FormFields = JsonSerializer.Serialize(NormalizeFormFields(request.FormFields));
    }

    /// <summary>Legt neue Kurstermine an, aktualisiert bestehende und entfernt nicht mehr angefragte Termine.</summary>
    private async Task ApplySessionsAsync(
        Guid organizationId, Course course, IReadOnlyList<CourseSessionRequest> requests, CancellationToken cancellationToken)
    {
        if (requests.Count == 0) throw new ArgumentException("Bitte legen Sie mindestens einen Kurstermin an.");
        var existing = await db.CourseSessions.Where(item =>
            item.OrganizationId == organizationId && item.CourseId == course.CourseId).ToListAsync(cancellationToken);
        var keepIds = new HashSet<Guid>();
        foreach (var request in requests)
        {
            if (request.StartsAt is null || request.EndsAt is null) throw new ArgumentException("Kurstermine benötigen Start und Ende.");
            if (request.EndsAt <= request.StartsAt) throw new ArgumentException("Das Ende eines Kurstermins muss nach dem Beginn liegen.");
            var title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
            if (title?.Length > 200) throw new ArgumentException("Der Termintitel darf höchstens 200 Zeichen lang sein.");
            if (request.CourseSessionId is { } sessionId && sessionId != Guid.Empty)
            {
                var session = existing.FirstOrDefault(item => item.CourseSessionId == sessionId)
                    ?? throw new ArgumentException("Ein Kurstermin ist ungültig.");
                session.Title = title;
                session.StartsAt = request.StartsAt.Value;
                session.EndsAt = request.EndsAt.Value;
                keepIds.Add(sessionId);
            }
            else
            {
                var session = new CourseSession
                {
                    CourseSessionId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
                    Title = title, StartsAt = request.StartsAt.Value, EndsAt = request.EndsAt.Value
                };
                db.CourseSessions.Add(session);
                keepIds.Add(session.CourseSessionId);
            }
        }
        var remove = existing.Where(item => !keepIds.Contains(item.CourseSessionId)).ToList();
        if (remove.Count > 0)
        {
            var removeIds = remove.Select(item => item.CourseSessionId).ToArray();
            var attendance = await db.CourseAttendances.Where(item => removeIds.Contains(item.CourseSessionId)).ToListAsync(cancellationToken);
            db.CourseAttendances.RemoveRange(attendance);
            db.CourseSessions.RemoveRange(remove);
        }
    }

    /// <summary>Normalisiert Zusatzfragen, vergibt fehlende Schlüssel und prüft Typen und Längen.</summary>
    private static IReadOnlyList<CourseFormField> NormalizeFormFields(IReadOnlyList<CourseFormFieldRequest> requests)
    {
        if (requests.Count > 30) throw new ArgumentException("Ein Kurs kann höchstens 30 Zusatzfragen enthalten.");
        var result = new List<CourseFormField>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var request in requests)
        {
            index++;
            var label = request.Label?.Trim();
            if (string.IsNullOrWhiteSpace(label) || label.Length > 200)
                throw new ArgumentException("Jede Zusatzfrage benötigt eine Bezeichnung mit höchstens 200 Zeichen.");
            var type = FormFieldTypes.FirstOrDefault(item => string.Equals(item, request.Type?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("Der Typ einer Zusatzfrage ist ungültig.");
            var key = string.IsNullOrWhiteSpace(request.Key) ? $"q{index}" : request.Key.Trim();
            if (key.Length > 50 || key.Any(character => !(char.IsLetterOrDigit(character) || character is '_' or '-')))
                throw new ArgumentException("Der Schlüssel einer Zusatzfrage ist ungültig.");
            if (!keys.Add(key))
            {
                var suffix = index;
                while (!keys.Add($"{key}_{suffix}")) suffix++;
                key = $"{key}_{suffix}";
            }
            result.Add(new CourseFormField(key, label, type, request.Required));
        }
        return result;
    }

    /// <summary>Liest gespeicherte Zusatzfragen defensiv aus dem JSON-Feld.</summary>
    private static IReadOnlyList<CourseFormField> ReadFormFields(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try { return JsonSerializer.Deserialize<List<CourseFormField>>(value) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Validiert und normalisiert Antworten auf die konfigurierten Zusatzfragen.</summary>
    private static IReadOnlyDictionary<string, string?> NormalizeAnswers(
        string? formFieldsJson, IReadOnlyDictionary<string, string?>? supplied)
    {
        var fields = ReadFormFields(formFieldsJson);
        var answers = supplied ?? new Dictionary<string, string?>();
        var configured = fields.Select(field => field.Key).ToHashSet(StringComparer.Ordinal);
        var unknown = answers.Keys.FirstOrDefault(key => !configured.Contains(key));
        if (unknown is not null) throw new ArgumentException($"Die Frage '{unknown}' ist für diesen Kurs nicht zulässig.");
        var normalized = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            var raw = answers.TryGetValue(field.Key, out var value) ? value?.Trim() : null;
            if (field.Type == "Checkbox")
            {
                var normalizedValue = raw?.ToLowerInvariant() switch
                {
                    null or "" or "false" or "0" or "off" => "false",
                    "true" or "1" or "on" => "true",
                    _ => throw new ArgumentException($"Die Antwort auf '{field.Label}' ist ungültig.")
                };
                if (field.Required && normalizedValue != "true")
                    throw new ArgumentException($"Die Antwort auf '{field.Label}' ist erforderlich.");
                normalized[field.Key] = normalizedValue;
                continue;
            }
            if (field.Required && string.IsNullOrWhiteSpace(raw))
                throw new ArgumentException($"Die Antwort auf '{field.Label}' ist erforderlich.");
            if (string.IsNullOrWhiteSpace(raw))
            {
                normalized[field.Key] = null;
                continue;
            }
            if (raw.Length > 4000) throw new ArgumentException($"Die Antwort auf '{field.Label}' ist zu lang.");
            if (field.Type == "Email" && !IsValidEmail(raw))
                throw new ArgumentException($"Die Antwort auf '{field.Label}' enthält keine gültige E-Mail-Adresse.");
            if (field.Type == "Date" && !DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new ArgumentException($"Die Antwort auf '{field.Label}' enthält kein gültiges Datum.");
            normalized[field.Key] = raw;
        }
        return normalized;
    }

    /// <summary>Bildet die Verwaltungsantwort eines Kurses mit aufgelösten Terminen, Leitung und Kennzahlen.</summary>
    private async Task<CourseResponse> BuildCourseResponseAsync(Course course, CancellationToken cancellationToken)
    {
        var sessions = await LoadSessionsAsync(course.OrganizationId, course.CourseId, cancellationToken);
        var leaders = await (from assignment in db.CourseLeaderAssignments.AsNoTracking()
            join administrator in db.Users.AsNoTracking() on assignment.AdministratorId equals administrator.Id
            where assignment.OrganizationId == course.OrganizationId && assignment.CourseId == course.CourseId &&
                  administrator.OrganizationId == course.OrganizationId
            select new { administrator.Id, administrator.FirstName, administrator.LastName, administrator.Email })
            .ToListAsync(cancellationToken);
        var confirmedCount = await db.CourseEnrollments.CountAsync(item =>
            item.OrganizationId == course.OrganizationId && item.CourseId == course.CourseId && item.Status == "Confirmed", cancellationToken);
        var activeCount = await db.CourseEnrollments.CountAsync(item =>
            item.OrganizationId == course.OrganizationId && item.CourseId == course.CourseId &&
            ActiveSpotStatuses.Contains(item.Status), cancellationToken);
        var waitlistCount = await db.CourseWaitlistEntries.CountAsync(item =>
            item.OrganizationId == course.OrganizationId && item.CourseId == course.CourseId &&
            (item.Status == "Waiting" || item.Status == "Offered"), cancellationToken);
        var leaderNames = leaders.Select(item =>
            string.Join(" ", new[] { item.FirstName, item.LastName }.Where(value => !string.IsNullOrWhiteSpace(value))) is { Length: > 0 } name
                ? name : item.Email ?? "Administration").ToList();
        if (!string.IsNullOrWhiteSpace(course.LeaderName)) leaderNames.Insert(0, course.LeaderName);
        return new CourseResponse(
            course.CourseId, course.Title, course.Description, course.Category, course.LocationId,
            await LoadLocationNameAsync(course.OrganizationId, course.LocationId, course.LocationText, cancellationToken),
            course.MemberPrice, course.ExternalPrice, course.Currency, course.MinParticipants, course.MaxParticipants,
            course.RegistrationDeadline, course.CancellationFee, course.RequiresParticipationProof, course.IsPublished,
            course.IsMembersOnly, course.LeaderName, sessions, leaders.Select(item => item.Id).ToArray(), leaderNames,
            ReadFormFields(course.FormFields), confirmedCount, waitlistCount, course.CreatedAt, course.UpdatedAt);
    }

    /// <summary>Lädt alle Anmeldungen eines Kurses und reichert sie mit Position und Kontaktdaten an.</summary>
    private async Task<IReadOnlyList<CourseEnrollmentAdminResponse>> LoadEnrollmentResponsesAsync(
        Course course, CancellationToken cancellationToken)
    {
        var enrollments = await db.CourseEnrollments.AsNoTracking().Where(item =>
            item.OrganizationId == course.OrganizationId && item.CourseId == course.CourseId)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.CourseEnrollmentId).ToListAsync(cancellationToken);
        var waitlist = await db.CourseWaitlistEntries.AsNoTracking().Where(item =>
            item.OrganizationId == course.OrganizationId && item.CourseId == course.CourseId)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.CourseWaitlistEntryId).ToListAsync(cancellationToken);
        var waitingEntries = waitlist.Where(item => item.Status == "Waiting").ToList();
        var positions = waitingEntries.Select((entry, index) => new { entry.CourseEnrollmentId, Position = index + 1 })
            .ToDictionary(item => item.CourseEnrollmentId, item => item.Position);
        var memberIds = enrollments.Where(item => item.MemberId != null).Select(item => item.MemberId!.Value).Distinct().ToArray();
        var participantIds = enrollments.Where(item => item.ParticipantId != null).Select(item => item.ParticipantId!.Value).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item =>
            item.OrganizationId == course.OrganizationId && memberIds.Contains(item.MemberId))
            .ToDictionaryAsync(item => item.MemberId, cancellationToken);
        var participants = await db.Participants.AsNoTracking().Where(item =>
            item.OrganizationId == course.OrganizationId && participantIds.Contains(item.ParticipantId))
            .ToDictionaryAsync(item => item.ParticipantId, cancellationToken);
        var result = new List<CourseEnrollmentAdminResponse>(enrollments.Count);
        foreach (var enrollment in enrollments)
        {
            members.TryGetValue(enrollment.MemberId ?? Guid.Empty, out var member);
            participants.TryGetValue(enrollment.ParticipantId ?? Guid.Empty, out var participant);
            var name = participant is not null ? ParticipantName(participant)
                : member is not null ? MemberName(member) : "Unbekannte Person";
            var company = participant?.CompanyName ?? member?.CompanyName;
            var email = participant is not null ? participant.Email : member?.PrimaryEmail;
            var phone = participant is not null ? participant.Phone : member?.Phone ?? member?.Mobile;
            var address = participant is not null
                ? FormatAddress(participant.AddressStreet, participant.AddressPostalCode, participant.AddressCity)
                : member?.Address is null ? null
                    : FormatAddress(member.Address.Street, member.Address.PostalCode, member.Address.City);
            var amountDue = enrollment.Status == "Cancelled" ? enrollment.CancellationFee : enrollment.PriceAtEnrollment;
            var hidePayer = participant?.ContactDeletedAt is not null;
            result.Add(new CourseEnrollmentAdminResponse(
                enrollment.CourseEnrollmentId, course.CourseId, course.Title, enrollment.MemberId,
                enrollment.ParticipantId, name, company, email, phone, address, enrollment.Status,
                enrollment.PriceAtEnrollment, enrollment.CancellationFee, amountDue, enrollment.Currency,
                enrollment.PaymentStatus, enrollment.PaidAt, hidePayer ? null : enrollment.PayerName,
                hidePayer ? null : enrollment.PayerEmail, hidePayer ? null : enrollment.PayerInvoiceAddress,
                !string.IsNullOrWhiteSpace(enrollment.PayerMandateReference),
                ParseAnswers(enrollment.Answers), enrollment.CreatedAt, enrollment.ConfirmedAt, enrollment.CancelledAt,
                enrollment.OfferExpiresAt, participant?.ContactDeletedAt,
                positions.TryGetValue(enrollment.CourseEnrollmentId, out var position) ? position : null));
        }
        return result;
    }

    /// <summary>Erstellt die Antwort für eine Kursbuchung der Mitglieder-App mit Teilnehmerkennzeichnung.</summary>
    private async Task<MemberCourseEnrollmentResponse> BuildMemberEnrollmentResponseAsync(
        CourseEnrollment enrollment, Guid viewerMemberId, CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == enrollment.OrganizationId && item.CourseId == enrollment.CourseId, cancellationToken);
        var sessions = await LoadSessionsAsync(enrollment.OrganizationId, enrollment.CourseId, cancellationToken);
        var amountDue = enrollment.Status == "Cancelled" ? enrollment.CancellationFee : enrollment.PriceAtEnrollment;
        var targetMember = enrollment.MemberId is { } memberId
            ? await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == enrollment.OrganizationId && item.MemberId == memberId, cancellationToken)
            : null;
        var isGroupMember = enrollment.MemberId is { } bookedMemberId && bookedMemberId != viewerMemberId;
        return new MemberCourseEnrollmentResponse(
            enrollment.CourseEnrollmentId, enrollment.CourseId, course?.Title ?? "Unbekannter Kurs",
            course?.Category,
            course is null ? null : await LoadLocationNameAsync(enrollment.OrganizationId, course.LocationId, course.LocationText, cancellationToken),
            enrollment.Status, enrollment.PriceAtEnrollment, enrollment.CancellationFee, amountDue, enrollment.Currency,
            enrollment.PaymentStatus, enrollment.PaidAt, enrollment.OfferExpiresAt, enrollment.CreatedAt,
            enrollment.ConfirmedAt, enrollment.CancelledAt, sessions, ParseAnswers(enrollment.Answers),
            targetMember is null ? null : MemberName(targetMember),
            enrollment.MemberId,
            isGroupMember);
    }

    /// <summary>Ermittelt die Mitgliedskennungen der Zahlergemeinschaft eines Mitglieds über die Zahlendenzuordnung.</summary>
    private async Task<HashSet<Guid>> LoadPayerGroupMemberIdsAsync(
        Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var assignments = await db.ContributionPayerAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => new { item.MemberId, item.PayerMemberId })
            .ToListAsync(cancellationToken);
        var payerByMember = new Dictionary<Guid, Guid>();
        foreach (var assignment in assignments)
        {
            if (assignment.PayerMemberId is { } payerId && payerId != assignment.MemberId)
                payerByMember[assignment.MemberId] = payerId;
        }
        Guid ResolveRoot(Guid id)
        {
            var visited = new HashSet<Guid>();
            var current = id;
            while (visited.Add(current) && payerByMember.TryGetValue(current, out var payerId))
                current = payerId;
            return current;
        }
        var root = ResolveRoot(memberId);
        var result = new HashSet<Guid> { memberId, root };
        foreach (var id in payerByMember.Keys)
        {
            if (ResolveRoot(id) == root) result.Add(id);
        }
        return result;
    }

    /// <summary>Storniert eine Anmeldung, löscht Reservierungstoken und berechnet den Stornobetrag.</summary>
    private async Task CancelEnrollmentInternalAsync(
        Course course, CourseEnrollment enrollment, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await EnsureNotInExportedRunAsync(enrollment, cancellationToken);
        var wasConfirmed = enrollment.Status == "Confirmed";
        var wasOffered = enrollment.Status == "Offered";
        var wasWaitlisted = enrollment.Status == "Waitlisted";
        var entry = await db.CourseWaitlistEntries.SingleOrDefaultAsync(item =>
            item.CourseEnrollmentId == enrollment.CourseEnrollmentId, cancellationToken);
        if (entry is not null) entry.Status = wasOffered ? "Expired" : "Cancelled";
        enrollment.Status = "Cancelled";
        enrollment.CancelledAt = now;
        enrollment.CancellationFee = wasConfirmed ? course.CancellationFee : 0m;
        enrollment.OfferExpiresAt = null;
        enrollment.ConfirmationTokenHash = null;
        enrollment.ConfirmationTokenExpiresAt = null;
        enrollment.PaymentStatus = wasConfirmed && course.CancellationFee > 0 && enrollment.PaymentStatus != "Paid"
            ? "Open"
            : wasWaitlisted || wasOffered || (wasConfirmed && course.CancellationFee == 0)
                ? (enrollment.PaymentStatus == "Paid" ? "Paid" : "Cancelled")
                : enrollment.PaymentStatus;
        if (!string.IsNullOrWhiteSpace(enrollment.PayerMandateReference) && enrollment.Status == "Cancelled")
        {
            // Das Mandat bleibt für mögliche Stornogebühren erhalten; die Anmeldung selbst trägt keine Reservierung mehr.
        }
    }

    /// <summary>Versendet die Bestätigung einer bereits gespeicherten Stornierung.</summary>
    private async Task SendCancellationEmailAsync(Course course, CourseEnrollment enrollment, CancellationToken cancellationToken)
    {
        var (name, email) = await GetEnrollmentRecipientAsync(enrollment, cancellationToken);
        if (string.IsNullOrWhiteSpace(email)) return;
        var fee = FormatMoney(enrollment.CancellationFee, enrollment.Currency);
        var feeLine = enrollment.CancellationFee > 0
            ? $"Stornobetrag: {fee}\r\n"
            : "";
        var body = $"Guten Tag {name},\r\n\r\nIhre Anmeldung für den Kurs „{course.Title}“ wurde storniert.\r\n" +
            feeLine + "\r\n" + await OrganizationNameAsync(course.OrganizationId, cancellationToken);
        var values = await BuildEnrollmentValuesAsync(enrollment, course.Title, email, cancellationToken);
        values["Stornobetrag"] = fee;
        await SendCourseNotificationEmailAsync(course.OrganizationId, "CourseCancellation", values, email,
            "Stornobestätigung Kursanmeldung", body, enrollment.CourseEnrollmentId, "CourseEnrollment", cancellationToken);
    }

    /// <summary>Verhindert Änderungen an Positionen, deren exportierte Lastschrift noch nicht abgeschlossen ist.</summary>
    private async Task EnsureNotInExportedRunAsync(CourseEnrollment enrollment, CancellationToken cancellationToken)
    {
        if (enrollment.CoursePaymentRunId is { } runId && await db.CoursePaymentRuns.AnyAsync(item =>
                item.OrganizationId == enrollment.OrganizationId && item.CoursePaymentRunId == runId &&
                item.Status == "Exported", cancellationToken))
            throw new InvalidOperationException("Die Kursgebühr ist in einer exportierten Lastschrift enthalten. Bitte schließen Sie zuerst den Kurslauf ab.");
    }

    /// <summary>Bestätigt eine Anmeldung, verknüpft die Warteliste als nachgerückt und sendet die Bestätigungsmail.</summary>
    private async Task<PublicCourseConfirmationResponse> ConfirmEnrollmentAsync(
        CourseEnrollment enrollment, Course course, DateTimeOffset now, string organizationName,
        IDbContextTransaction? transaction, CancellationToken cancellationToken)
    {
        enrollment.Status = "Confirmed";
        enrollment.ConfirmedAt = now;
        enrollment.OfferExpiresAt = null;
        enrollment.ConfirmationTokenHash = null;
        enrollment.ConfirmationTokenExpiresAt = null;
        var entry = await db.CourseWaitlistEntries.SingleOrDefaultAsync(item =>
            item.CourseEnrollmentId == enrollment.CourseEnrollmentId, cancellationToken);
        if (entry is not null) entry.Status = "Promoted";
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            await transaction.DisposeAsync();
        }
        var (name, email) = await GetEnrollmentRecipientAsync(enrollment, cancellationToken);
        if (!string.IsNullOrWhiteSpace(email))
        {
            var fee = FormatMoney(enrollment.PriceAtEnrollment, enrollment.Currency);
            var body = $"Guten Tag {name},\r\n\r\nIhre Anmeldung für den Kurs „{course.Title}“ ist bestätigt.\r\n" +
                $"Teilnahmegebühr: {fee}\r\n\r\n{organizationName}";
            var values = await BuildEnrollmentValuesAsync(enrollment, course.Title, email, cancellationToken);
            values["Kursgebühr"] = fee;
            await SendCourseNotificationEmailAsync(enrollment.OrganizationId, "CourseRegistrationConfirmed", values,
                email!, "Kursanmeldung bestätigt", body, enrollment.CourseEnrollmentId, "CourseEnrollment", cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
        return new PublicCourseConfirmationResponse(true, "Confirmed", "Ihre Kursanmeldung ist bestätigt.",
            course.Title, organizationName);
    }

    /// <summary>Lässt so viele wartende Personen nachrücken, wie freie Plätze vorhanden sind.</summary>
    private async Task PromoteWaitlistAsync(Course course, DateTimeOffset now, CancellationToken cancellationToken)
    {
        while (true)
        {
            await using var transaction = await OrganizationWriteLock.BeginAsync(db, course.OrganizationId, cancellationToken);
            var sessions = await LoadSessionsAsync(course.OrganizationId, course.CourseId, cancellationToken);
            if (sessions.Count == 0 || sessions.Max(item => item.EndsAt) <= now) break;
            var active = await CountActiveSpotsAsync(course.OrganizationId, course.CourseId, cancellationToken);
            var capacity = await db.Courses.AsNoTracking().Where(item => item.OrganizationId == course.OrganizationId &&
                item.CourseId == course.CourseId).Select(item => (int?)item.MaxParticipants).SingleOrDefaultAsync(cancellationToken);
            if (capacity is null || active >= capacity.Value) break;
            var next = await db.CourseWaitlistEntries.Where(item =>
                    item.OrganizationId == course.OrganizationId && item.CourseId == course.CourseId &&
                    item.Status == "Waiting")
                .OrderBy(item => item.CreatedAt).ThenBy(item => item.CourseWaitlistEntryId)
                .FirstOrDefaultAsync(cancellationToken);
            if (next is null) break;
            await db.Entry(next).ReloadAsync(cancellationToken);
            var enrollment = await db.CourseEnrollments.SingleOrDefaultAsync(item =>
                item.OrganizationId == course.OrganizationId && item.CourseId == course.CourseId &&
                item.CourseEnrollmentId == next.CourseEnrollmentId, cancellationToken);
            if (enrollment is not null) await db.Entry(enrollment).ReloadAsync(cancellationToken);
            if (enrollment is null || enrollment.Status != "Waitlisted")
            {
                next.Status = "Cancelled";
                await db.SaveChangesAsync(cancellationToken);
                if (transaction is not null) await transaction.CommitAsync(cancellationToken);
                continue;
            }
            var (rawToken, hash) = CreateToken();
            enrollment.Status = "Offered";
            enrollment.OfferedAt = now;
            enrollment.OfferExpiresAt = now.AddHours(24);
            enrollment.ConfirmationTokenHash = hash;
            enrollment.ConfirmationTokenExpiresAt = now.AddHours(24);
            next.Status = "Offered";
            next.OfferedAt = now;
            next.OfferExpiresAt = now.AddHours(24);
            var (name, email) = await GetEnrollmentRecipientAsync(enrollment, cancellationToken);
            string? body = null;
            string? offerLink = null;
            if (!string.IsNullOrWhiteSpace(email))
            {
                var baseUrl = await ResolvePublicBaseUrlAsync(course.OrganizationId, null, cancellationToken);
                offerLink = $"{baseUrl}/?kursbestaetigung={Uri.EscapeDataString(rawToken)}";
                body = $"Guten Tag {name},\r\n\r\nfür den Kurs „{course.Title}“ ist ein Platz frei geworden. " +
                    $"Bitte bestätigen Sie den Platz innerhalb von 24 Stunden: {offerLink}\r\n\r\n" +
                    await OrganizationNameAsync(course.OrganizationId, cancellationToken);
            }
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
            }
            if (body is not null)
            {
                var values = await BuildEnrollmentValuesAsync(enrollment, course.Title, email, cancellationToken);
                values["Link"] = offerLink ?? "";
                await SendCourseNotificationEmailAsync(course.OrganizationId, "CourseWaitlistOffer", values, email!,
                    "Nachrücken: Platz im Kurs verfügbar", body, enrollment.CourseEnrollmentId, "CourseEnrollment", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }

    /// <summary>Ermittelt Empfängername und E-Mail aus Mitglied oder Teilnehmer der Anmeldung.</summary>
    private async Task<(string Name, string? Email)> GetEnrollmentRecipientAsync(
        CourseEnrollment enrollment, CancellationToken cancellationToken)
    {
        if (enrollment.MemberId is { } memberId)
        {
            var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == enrollment.OrganizationId && item.MemberId == memberId, cancellationToken);
            return (member is null ? enrollment.PayerName ?? "Teilnehmende Person" : MemberName(member),
                member?.PrimaryEmail ?? enrollment.PayerEmail);
        }
        if (enrollment.ParticipantId is { } participantId)
        {
            var participant = await db.Participants.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == enrollment.OrganizationId && item.ParticipantId == participantId, cancellationToken);
            return (participant is null ? enrollment.PayerName ?? "Teilnehmende Person" : ParticipantName(participant),
                participant?.Email ?? enrollment.PayerEmail);
        }
        return (enrollment.PayerName ?? "Teilnehmende Person", enrollment.PayerEmail);
    }

    /// <summary>Erzeugt Platzhalterwerte einer Kursbenachrichtigung aus Personendaten und Kurskontext.</summary>
    private async Task<Dictionary<string, string>> CreateCourseValuesAsync(Guid organizationId, string? firstName,
        string? lastName, string? companyName, string? memberNumber, string? email, string? displayName,
        string courseTitle, CancellationToken cancellationToken)
    {
        var organizationName = await OrganizationNameAsync(organizationId, cancellationToken);
        var values = NotificationPlaceholderValues.Create(organizationName, email);
        NotificationPlaceholderValues.SetPerson(values, firstName, lastName, companyName, email, memberNumber, displayName);
        values["Kurs"] = courseTitle;
        return values;
    }

    /// <summary>Ermittelt Platzhalterwerte einer Kursbenachrichtigung für die Empfängerperson der Anmeldung.</summary>
    private async Task<Dictionary<string, string>> BuildEnrollmentValuesAsync(CourseEnrollment enrollment,
        string courseTitle, string? email, CancellationToken cancellationToken)
    {
        var organizationName = await OrganizationNameAsync(enrollment.OrganizationId, cancellationToken);
        var values = NotificationPlaceholderValues.Create(organizationName, email);
        if (enrollment.MemberId is { } memberId)
        {
            var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == enrollment.OrganizationId && item.MemberId == memberId, cancellationToken);
            if (member is not null) NotificationPlaceholderValues.SetMember(values, member);
        }
        else if (enrollment.ParticipantId is { } participantId)
        {
            var participant = await db.Participants.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == enrollment.OrganizationId && item.ParticipantId == participantId, cancellationToken);
            if (participant is not null)
                NotificationPlaceholderValues.SetPerson(values, participant.FirstName, participant.LastName,
                    participant.CompanyName, participant.Email, displayName: ParticipantName(participant));
        }
        values["E-Mail"] = email ?? values.GetValueOrDefault("E-Mail", "");
        if (string.IsNullOrWhiteSpace(values["Name"])) values["Name"] = enrollment.PayerName ?? "Teilnehmende Person";
        values["Kurs"] = courseTitle;
        return values;
    }

    /// <summary>Versendet eine Kursbenachrichtigung mit zugeordneter Vorlage oder eingebautem Standardtext.</summary>
    private async Task<string> SendCourseNotificationEmailAsync(Guid organizationId, string notificationType,
        Dictionary<string, string> values, string recipient, string defaultSubject, string defaultBody,
        Guid relatedEntityId, string relatedEntityType, CancellationToken cancellationToken)
    {
        var (subject, body) = notifications is null
            ? (defaultSubject, defaultBody)
            : await notifications.ResolveAsync(organizationId, notificationType, values,
                defaultSubject, defaultBody, cancellationToken);
        return await SendCourseEmailAsync(organizationId, recipient, subject, body,
            relatedEntityId, relatedEntityType, cancellationToken);
    }

    /// <summary>Versendet eine E-Mail über den gemeinsamen Versender und protokolliert das Ergebnis im Modul courses.</summary>
    private async Task<string> SendCourseEmailAsync(
        Guid organizationId, string recipient, string subject, string body, Guid relatedEntityId,
        string relatedEntityType, CancellationToken cancellationToken)
    {
        var sentAt = DateTimeOffset.UtcNow;
        var status = "Sent";
        string? error = null;
        try
        {
            await emailSender.SendAsync(organizationId, recipient, subject, body, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            status = "Failed";
            error = exception.Message.Length <= 1000 ? exception.Message : exception.Message[..1000];
        }
        db.EmailLogs.Add(new EmailLog
        {
            EmailLogId = Guid.NewGuid(), OrganizationId = organizationId, Module = "courses",
            Recipient = recipient, Subject = subject, SentAt = sentAt, Status = status,
            RelatedEntityType = relatedEntityType, RelatedEntityId = relatedEntityId,
            Body = MaskCourseSecrets(body), ErrorMessage = error
        });
        return status;
    }

    /// <summary>Maskiert einmalige Bestätigungstoken im gespeicherten Nachrichtentext der Email Logs.</summary>
    private static string MaskCourseSecrets(string body) =>
        Regex.Replace(body, @"(kursbestaetigung=)[^\s&""']+", "$1[entfernt]", RegexOptions.CultureInvariant);

    /// <summary>Lädt Mitgliederkonto und zugehöriges aktives Mitgliedsprofil.</summary>
    private async Task<(MemberAccount Account, Member Member)> LoadMemberContextAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
            item.MemberAccountId == memberAccountId, cancellationToken)
            ?? throw new KeyNotFoundException("Mitgliederzugang nicht gefunden.");
        var member = await db.Members.SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId == account.MemberId && !item.IsDeleted,
            cancellationToken) ?? throw new KeyNotFoundException("Mitglied nicht gefunden.");
        return (account, member);
    }

    /// <summary>Lädt die Termine eines Kurses in chronologischer Reihenfolge.</summary>
    private async Task<IReadOnlyList<CourseSessionResponse>> LoadSessionsAsync(
        Guid organizationId, Guid courseId, CancellationToken cancellationToken) =>
        (await db.CourseSessions.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && item.CourseId == courseId)
            .OrderBy(item => item.StartsAt).ThenBy(item => item.CourseSessionId).ToListAsync(cancellationToken))
        .Select(item => new CourseSessionResponse(item.CourseSessionId, item.Title, item.StartsAt, item.EndsAt)).ToArray();

    /// <summary>Zählt Anmeldungen, die aktuell einen Platz belegen oder reserviert haben.</summary>
    private async Task<int> CountActiveSpotsAsync(
        Guid organizationId, Guid courseId, CancellationToken cancellationToken) =>
        await db.CourseEnrollments.CountAsync(item =>
            item.OrganizationId == organizationId && item.CourseId == courseId &&
            (item.Status == "Confirmed" || item.Status == "PendingConfirmation" || item.Status == "Offered"),
            cancellationToken);

    /// <summary>Löst einen Ortsnamen gegen die zentrale Ortsliste auf oder speichert eine abweichende Eingabe.</summary>
    private async Task<(Guid? LocationId, string? LocationText)> ResolveLocationAsync(
        Guid organizationId, string locationName, CancellationToken cancellationToken)
    {
        var text = locationName.Trim();
        if (text.Length > 200) throw new ArgumentException("Der Ortsname darf höchstens 200 Zeichen lang sein.");
        if (text.Length == 0) return (null, null);
        var normalized = text.ToLower();
        var match = await db.Locations.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && item.Name.ToLower() == normalized)
            .OrderBy(item => item.LocationId)
            .Select(item => new { item.LocationId, item.Name }).FirstOrDefaultAsync(cancellationToken);
        return match is null ? (null, text) : (match.LocationId, null);
    }

    /// <summary>Löst den Ortsnamen eines Kurses aus Verknüpfung oder abweichender Eingabe auf.</summary>
    private async Task<string?> LoadLocationNameAsync(
        Guid organizationId, Guid? locationId, string? locationText, CancellationToken cancellationToken)
    {
        if (locationId is not null)
        {
            var name = await db.Locations.AsNoTracking().Where(item =>
                    item.OrganizationId == organizationId && item.LocationId == locationId.Value)
                .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        return string.IsNullOrWhiteSpace(locationText) ? null : locationText;
    }

    /// <summary>Löst die öffentliche Basisadresse aus den effektiven SMTP-Einstellungen oder der Anfrage auf.</summary>
    private async Task<string> ResolvePublicBaseUrlAsync(
        Guid organizationId, string? fallbackBaseUrl, CancellationToken cancellationToken)
    {
        var configured = smtpSettings is null
            ? await db.OrganizationSmtpSettings.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId).Select(item => item.PublicBaseUrl).SingleOrDefaultAsync(cancellationToken)
            : (await smtpSettings.GetAsync(organizationId, cancellationToken)).PublicBaseUrl;
        var value = !string.IsNullOrWhiteSpace(configured) ? configured : fallbackBaseUrl;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidOperationException("Für Kursbestätigungen ist eine gültige öffentliche Basisadresse erforderlich.");
        return value!.TrimEnd('/');
    }

    /// <summary>Liefert den Vereinsnamen für E-Mail-Texte.</summary>
    private async Task<string> OrganizationNameAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";

    /// <summary>Liest den konfigurierbaren Mitgliederbereich-Link aus den Organisationseinstellungen.</summary>
    private static string? ReadCourseMemberPortalUrl(Organization organization)
    {
        try
        {
            using var document = JsonDocument.Parse(organization.Settings);
            if (document.RootElement.TryGetProperty("courseMemberPortalUrl", out var value) &&
                value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();
                return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            }
        }
        catch (JsonException)
        {
            // Ungültige Einstellungen fallen auf die Standardwerte zurück.
        }
        return null;
    }

    /// <summary>Liest die Organisationseinstellungen als veränderbares Wörterbuch.</summary>
    private static Dictionary<string, object?> ReadSettingsObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, object?>(StringComparer.Ordinal);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ??
                   new Dictionary<string, object?>(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new Dictionary<string, object?>(StringComparer.Ordinal);
        }
    }

    /// <summary>Parst gespeicherte Antworten defensiv als Zeichenkettenwerte.</summary>
    private static IReadOnlyDictionary<string, string?> ParseAnswers(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string?>();
        try { return JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? new Dictionary<string, string?>(); }
        catch (JsonException) { return new Dictionary<string, string?>(); }
    }

    /// <summary>Erzeugt ein einmaliges Token im Klartext und speichert nur dessen SHA-256-Hash.</summary>
    private static (string Raw, string Hash) CreateToken()
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (raw, HashToken(raw));
    }

    /// <summary>Bildet den hexadezimalen SHA-256-Hash eines Bestätigungstokens.</summary>
    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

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

    /// <summary>Formatiert eine postalische Anschrift aus Straße, Postleitzahl und Ort.</summary>
    private static string? FormatAddress(string? street, string? postalCode, string? city)
    {
        var line = string.Join(" ", new[] { postalCode, city }.Where(value => !string.IsNullOrWhiteSpace(value)));
        var parts = new[] { street?.Trim(), line }.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
        return parts.Length == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>Bereinigt ein optionales Textfeld und prüft die Maximallänge.</summary>
    private static string? Clean(string? value, int maxLength, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength) throw new ArgumentException($"{label} darf höchstens {maxLength} Zeichen lang sein.");
        return trimmed;
    }

    /// <summary>Prüft eine E-Mail-Adresse auf ein gültiges Format.</summary>
    private static bool IsValidEmail(string value) =>
        MailAddress.TryCreate(value, out var address) && string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Prüft einen BIC mit 8 oder 11 Zeichen.</summary>
    private static bool IsValidBic(string value) =>
        value.Length is 8 or 11 && value.Take(6).All(character => character is >= 'A' and <= 'Z') &&
        value.Skip(6).All(char.IsAsciiLetterOrDigit);

    /// <summary>Formatiert einen Betrag mit Währung im deutschen Format.</summary>
    private static string FormatMoney(decimal amount, string currency) =>
        amount.ToString("N2", CultureInfo.GetCultureInfo("de-DE")) + " " + currency;
}
