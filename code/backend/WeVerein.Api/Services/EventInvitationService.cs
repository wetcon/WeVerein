using System.Net.Mail;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Leitet den Empfängerkreis aus der Terminsichtbarkeit ab und versendet iCalendar-Einladungen.</summary>
public sealed class EventInvitationService(
    WeVereinDbContext db,
    ISmtpSettingsService smtpSettings,
    IEmailSender emailSender,
    INotificationEmailService? notifications = null) : IEventInvitationService
{
    /// <summary>Zeigt adressierbare und übersprungene Empfänger, ohne zu versenden.</summary>
    public async Task<EventInvitationPreviewResponse?> PreviewAsync(
        Guid organizationId, Guid eventId, CancellationToken cancellationToken)
    {
        var eventItem = await db.Events.AsNoTracking().Include(item => item.Location)
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.EventId == eventId,
                cancellationToken);
        if (eventItem is null) return null;
        EnsureInvitable(eventItem);
        var candidates = await CandidatesAsync(organizationId, eventItem, cancellationToken);
        var previousLogs = await db.EmailLogs.AsNoTracking()
            .Where(log => log.OrganizationId == organizationId && log.Module == "events" &&
                log.RelatedEntityType == "Event" && log.RelatedEntityId == eventId)
            .OrderBy(log => log.SentAt).ThenBy(log => log.EmailLogId)
            .ToListAsync(cancellationToken);
        var latestByEmail = previousLogs
            .GroupBy(log => log.Recipient, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last().Status, StringComparer.OrdinalIgnoreCase);
        var isResend = previousLogs.Count > 0;
        var recipients = new List<EventInvitationRecipientPreview>();
        var skipped = new List<EventInvitationSkippedRecipient>();
        foreach (var member in candidates)
        {
            var name = DisplayName(member);
            if (member.IsDeleted)
            {
                skipped.Add(new EventInvitationSkippedRecipient(name, member.PrimaryEmail, "Mitglied gelöscht"));
                continue;
            }
            var email = member.PrimaryEmail?.Trim();
            if (string.IsNullOrWhiteSpace(email) || !MailAddress.TryCreate(email, out var address) ||
                !string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add(new EventInvitationSkippedRecipient(name, email, "E-Mail-Adresse fehlt oder ist ungültig"));
                continue;
            }
            if (member.EmailConsentStatus == "Revoked")
            {
                skipped.Add(new EventInvitationSkippedRecipient(name, email, "E-Mail-Versand widerrufen"));
                continue;
            }
            if (isResend && (!latestByEmail.TryGetValue(email, out var latest) || latest != "Failed"))
            {
                skipped.Add(new EventInvitationSkippedRecipient(name, email,
                    latest is null ? "Nicht erneut eingeladen" : "Bereits eingeladen"));
                continue;
            }
            recipients.Add(new EventInvitationRecipientPreview(name, email));
        }
        return new EventInvitationPreviewResponse(eventItem.EventId, eventItem.Title, eventItem.StartsAt,
            eventItem.EndsAt, isResend, recipients.Count, skipped.Count, recipients, skipped)
        { TargetIds = candidates.Where(x => !x.IsDeleted).Select(x => x.MemberId).ToArray() };
    }

    /// <summary>Versendet die bestätigte Einladung an den ermittelten Empfängerkreis.</summary>
    public async Task<EventInvitationSendResponse?> SendAsync(
        Guid organizationId, Guid actorId, Guid eventId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Der Versand muss ausdrücklich bestätigt werden.");
        var preview = await PreviewAsync(organizationId, eventId, cancellationToken);
        if (preview is null) return null;
        if (preview.RecipientCount == 0)
            throw new ArgumentException(preview.IsResend
                ? "Es gibt keine fehlgeschlagenen Empfänger für einen erneuten Versand."
                : "Es sind keine adressierbaren Empfänger vorhanden.");
        var eventItem = await db.Events.AsNoTracking().Include(item => item.Location)
            .SingleAsync(item => item.OrganizationId == organizationId && item.EventId == eventId, cancellationToken);
        EnsureInvitable(eventItem);
        var effective = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        if (!effective.IsComplete())
            throw new SmtpConfigurationException("Die SMTP-Konfiguration ist unvollständig.");
        if (!Uri.TryCreate(effective.PublicBaseUrl, UriKind.Absolute, out var baseUri))
            throw new SmtpConfigurationException("Die öffentliche Basis-URL ist ungültig.");
        var link = new Uri(baseUri, $"/?mitgliederbereich=1#termin={Uri.EscapeDataString(eventId.ToString())}");
        var timeZone = await OrganizationTimeZoneAsync(organizationId, cancellationToken);
        var location = eventItem.Location is not null
            ? string.Join(", ", new[] { eventItem.Location.Name, eventItem.Location.Address }
                .Where(part => !string.IsNullOrWhiteSpace(part)))
            : eventItem.LocationText;
        var ics = CalendarFile.Build(eventItem.EventId, eventItem.Title, eventItem.Description,
            eventItem.StartsAt, eventItem.EndsAt, location, "REQUEST");
        var attachmentName = CalendarFile.SanitizeFileName(eventItem.Title) + ".ics";
        var organizationName = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var recipientEmails = preview.Recipients.Select(item => item.Email).ToArray();
        var recipientMembers = await db.Members.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && item.PrimaryEmail != null &&
                recipientEmails.Contains(item.PrimaryEmail))
            .ToListAsync(cancellationToken);
        var membersByEmail = recipientMembers
            .GroupBy(item => item.PrimaryEmail!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var startsAt = FormatLocal(eventItem.StartsAt, timeZone);
        var endsAt = FormatLocal(eventItem.EndsAt, timeZone);
        var defaultSubject = $"Einladung: {eventItem.Title}";
        var defaultBody = BuildBody(eventItem, link, timeZone);
        var logs = new List<EmailLog>();
        var success = 0;
        var failed = 0;
        var now = DateTimeOffset.UtcNow;
        foreach (var recipient in preview.Recipients)
        {
            var values = NotificationPlaceholderValues.Create(organizationName, recipient.Email);
            if (!membersByEmail.TryGetValue(recipient.Email, out var member))
                NotificationPlaceholderValues.SetPerson(values, null, null, null, recipient.Email, displayName: recipient.Name);
            else NotificationPlaceholderValues.SetMember(values, member);
            values["Termin"] = eventItem.Title;
            values["Beginn"] = startsAt;
            values["Ende"] = endsAt;
            values["Ort"] = location ?? "";
            values["Link"] = link.ToString();
            var (subject, body) = notifications is null
                ? (defaultSubject, defaultBody)
                : await notifications.ResolveAsync(organizationId, "EventInvitation", values,
                    defaultSubject, defaultBody, cancellationToken);
            var status = "Sent";
            string? error = null;
            try
            {
                await emailSender.SendAsync(organizationId, recipient.Email, subject, body,
                    [new EmailAttachment(attachmentName, "text/calendar", ics)], cancellationToken);
                success++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                status = "Failed";
                failed++;
                error = Truncate(exception.Message, 1000);
            }
            logs.Add(new EmailLog
            {
                EmailLogId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Module = "events",
                Recipient = recipient.Email,
                Subject = subject,
                SentAt = now,
                Status = status,
                RelatedEntityType = "Event",
                RelatedEntityId = eventId,
                Body = body,
                ErrorMessage = error
            });
        }
        var invitation = new EventInvitation
        {
            EventInvitationId = Guid.NewGuid(),
            OrganizationId = organizationId,
            EventId = eventId,
            RequestedBy = actorId,
            InvitedAt = now,
            RecipientCount = preview.Recipients.Count,
            SkippedCount = preview.SkippedCount,
            Status = failed == 0 ? "Sent" : success == 0 ? "Failed" : "PartiallyFailed"
        };
        db.EventInvitations.Add(invitation);
        if (!preview.IsResend)
        {
            db.EventInvitationRecipients.AddRange(preview.TargetIds.Select(id => new EventInvitationRecipient
            {
                OrganizationId = organizationId, EventInvitationId = invitation.EventInvitationId, MemberId = id
            }));
        }
        db.EmailLogs.AddRange(logs);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            EntityType = "Event",
            EntityId = eventId,
            Action = "EventInvitationSent",
            OccurredAt = now,
            ChangeSummary = $"Termineinladung versendet: {preview.Recipients.Count} Empfänger ({success} erfolgreich, {failed} fehlgeschlagen)."
        });
        await db.SaveChangesAsync(cancellationToken);
        return new EventInvitationSendResponse(invitation.EventInvitationId, invitation.RecipientCount,
            success, failed, invitation.SkippedCount, invitation.Status);
    }

    /// <summary>Prüft, ob ein gespeicherter Termin vollständig einladbar ist.</summary>
    private static void EnsureInvitable(Event eventItem)
    {
        if (eventItem.CancelledAt != null) throw new ArgumentException("Der Termin wurde abgesagt.");
        if (string.IsNullOrWhiteSpace(eventItem.Title))
            throw new ArgumentException("Der Termin benötigt einen Titel.");
        if (eventItem.StartsAt == default || eventItem.EndsAt == default || eventItem.EndsAt < eventItem.StartsAt)
            throw new ArgumentException("Der Termin benötigt einen gültigen Zeitraum.");
    }

    /// <summary>Ermittelt die Kandidaten aus Sichtbarkeit und Zielgruppen ohne Teilnahmeantworten zu berücksichtigen.</summary>
    private async Task<IReadOnlyList<Member>> CandidatesAsync(
        Guid organizationId, Event eventItem, CancellationToken cancellationToken)
    {
        if (eventItem.Visibility is not ("Public" or "Internal" or "Group"))
            return [];
        if (eventItem.Visibility is "Public" or "Internal")
            return await db.Members.AsNoTracking().Where(member => member.OrganizationId == organizationId)
                .OrderBy(member => member.LastName).ThenBy(member => member.FirstName).ThenBy(member => member.MemberId)
                .ToListAsync(cancellationToken);
        var groupIds = ReadGroupIds(eventItem.TargetGroupIds);
        if (groupIds.Length == 0) return [];
        var today = await OrganizationTodayAsync(organizationId, cancellationToken);
        var memberIds = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MemberId != null &&
                groupIds.Contains(item.GroupId) &&
                (item.ValidFrom == null || item.ValidFrom <= today) &&
                (item.ValidUntil == null || item.ValidUntil >= today))
            .Select(item => item.MemberId!.Value).Distinct().ToListAsync(cancellationToken);
        return await db.Members.AsNoTracking()
            .Where(member => member.OrganizationId == organizationId && memberIds.Contains(member.MemberId))
            .OrderBy(member => member.LastName).ThenBy(member => member.FirstName).ThenBy(member => member.MemberId)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Erzeugt den Klartext der Einladung mit Link in den Mitgliederbereich.</summary>
    private static string BuildBody(Event eventItem, Uri link, string timeZoneId)
    {
        var startsAt = FormatLocal(eventItem.StartsAt, timeZoneId);
        var endsAt = FormatLocal(eventItem.EndsAt, timeZoneId);
        var locationText = eventItem.Location is not null
            ? string.Join(", ", new[] { eventItem.Location.Name, eventItem.Location.Address }
                .Where(part => !string.IsNullOrWhiteSpace(part)))
            : eventItem.LocationText;
        var location = string.IsNullOrWhiteSpace(locationText) ? "Kein Ort angegeben" : locationText;
        return $"Sie sind eingeladen: {eventItem.Title}\r\n\r\n" +
            $"Beginn: {startsAt}\r\nEnde: {endsAt}\r\nOrt: {location}\r\n\r\n" +
            $"Im Mitgliederbereich können Sie zu- oder absagen:\r\n{link}\r\n\r\n" +
            "Der Termin ist zusätzlich als Kalenderdatei angehängt.";
    }

    /// <summary>Liest gespeicherte Zielgruppenkennungen defensiv.</summary>
    private static Guid[] ReadGroupIds(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try { return JsonSerializer.Deserialize<Guid[]>(value) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Formatiert einen UTC-Zeitpunkt in der Zeitzone der Organisation.</summary>
    internal static string FormatLocal(DateTimeOffset value, string timeZoneId)
    {
        try { return TimeZoneInfo.ConvertTime(value, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)).ToString("dd.MM.yyyy HH:mm"); }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return value.UtcDateTime.ToString("dd.MM.yyyy HH:mm");
        }
    }

    /// <summary>Kürzt lange Fehlermeldungen auf die Protokollgrenze.</summary>
    private static string? Truncate(string? value, int length) =>
        value is null ? null : value.Length <= length ? value : value[..length];

    /// <summary>Erzeugt den Anzeigenamen eines Mitglieds.</summary>
    private static string DisplayName(Member member) =>
        !string.IsNullOrWhiteSpace(member.CompanyName)
            ? member.CompanyName
            : string.Join(" ", new[] { member.FirstName, member.LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } name
                ? name
                : member.PrimaryEmail ?? "Mitglied";

    /// <summary>Ermittelt die Zeitzone der Organisation.</summary>
    private async Task<string> OrganizationTimeZoneAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleOrDefaultAsync(cancellationToken) ?? "UTC";

    /// <summary>Ermittelt das heutige Datum in der Zeitzone der Organisation.</summary>
    private async Task<DateOnly> OrganizationTodayAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var zoneId = await OrganizationTimeZoneAsync(organizationId, cancellationToken);
        try { return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zoneId)).DateTime); }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        }
    }
}
