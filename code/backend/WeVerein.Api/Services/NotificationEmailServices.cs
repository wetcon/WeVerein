using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Beschreibt eine fest unterstützte Systembenachrichtigung samt Platzhalterregeln.</summary>
public sealed record NotificationTypeDefinition(
    string NotificationType,
    string DisplayName,
    string Module,
    IReadOnlyList<string> AdditionalPlaceholders,
    IReadOnlyList<string> RequiredBodyPlaceholders);

/// <summary>Hält den fest definierten Katalog der Benachrichtigungsarten und deren Platzhalterprüfung vor.</summary>
public static class NotificationEmailCatalog
{
    /// <summary>Enthält alle unterstützten Benachrichtigungsarten in stabiler Reihenfolge.</summary>
    public static readonly IReadOnlyList<NotificationTypeDefinition> All =
    [
        new("AdministrationPasswordReset", "Passwort zurücksetzen (Administrationskonto)", "administration", ["Link"], ["Link"]),
        new("AdministrationInvitation", "Einladung zum Administrationskonto", "administration", ["Link"], ["Link"]),
        new("MemberPasswordReset", "Passwort zurücksetzen (Mitgliederzugang)", "member-portal", ["Link"], ["Link"]),
        new("MemberInvitation", "Einladung zum Mitgliederzugang", "member-portal", ["Link"], ["Link"]),
        new("PortalMessageNotification", "Benachrichtigung über Portalnachricht", "member-portal", ["Betreff", "Nachricht"], []),
        new("AdmissionSubmissionConfirmation", "Eingangsbestätigung Mitgliedsantrag", "integrations", ["Vorgangsnummer"], []),
        new("AdmissionApproval", "Aufnahmebestätigung Mitgliedsantrag", "integrations", ["Beitrag", "Abteilungen", "Mandatsreferenz"], []),
        new("CourseConfirmationRequest", "Bestätigung der Kursanmeldung", "courses", ["Kurs", "Link"], ["Link"]),
        new("CourseWaitlistRegistration", "Aufnahme in die Kurs-Warteliste", "courses", ["Kurs"], []),
        new("CourseRegistrationConfirmed", "Bestätigung einer Kursbuchung", "courses", ["Kurs", "Kursgebühr"], []),
        new("CourseWaitlistOffer", "Nachrücken aus der Kurs-Warteliste", "courses", ["Kurs", "Link"], ["Link"]),
        new("CourseCancellation", "Stornobestätigung Kursanmeldung", "courses", ["Kurs", "Stornobetrag"], []),
        new("EventInvitation", "Termineinladung", "events", ["Termin", "Beginn", "Ende", "Ort", "Link"], []),
        new("ContributionPreNotification", "SEPA-Vorabinformation zum Beitragslauf", "ContributionRunPreNotification", ["Beitragsjahr", "Positionen", "Gesamtsumme", "Einzugsdatum"], ["Positionen", "Gesamtsumme", "Einzugsdatum"])
    ];

    /// <summary>Sucht eine Benachrichtigungsart anhand ihres festen Schlüssels.</summary>
    public static bool TryGet(string? notificationType, out NotificationTypeDefinition definition)
    {
        definition = All.FirstOrDefault(item => string.Equals(item.NotificationType, notificationType, StringComparison.Ordinal))!;
        return definition is not null;
    }

    /// <summary>Liefert die für eine Benachrichtigungsart insgesamt zulässigen Platzhalter.</summary>
    public static IReadOnlyList<string> AllowedPlaceholders(NotificationTypeDefinition definition) =>
        EmailPlaceholderRenderer.GeneralPlaceholders.Concat(definition.AdditionalPlaceholders).ToArray();

    /// <summary>Prüft Betreff und Text einer Vorlage auf zulässige und im Text erforderliche Platzhalter.</summary>
    public static void ValidateForNotification(NotificationTypeDefinition definition, string subject, string body)
    {
        EmailPlaceholderRenderer.Validate(subject, body, AllowedPlaceholders(definition));
        foreach (var required in definition.RequiredBodyPlaceholders)
        {
            var token = "{{" + required + "}}";
            if (!body.Contains(token, StringComparison.Ordinal))
                throw new ArgumentException($"Der Platzhalter {token} ist für „{definition.DisplayName}“ im Nachrichtentext erforderlich.");
        }
    }

    /// <summary>Erzeugt den eingebauten Standardtext einer Benachrichtigungsart mit Beispieldaten für die Vorschau.</summary>
    public static (string Subject, string Body) DefaultPreview(NotificationTypeDefinition definition, IReadOnlyDictionary<string, string> values)
    {
        var (subject, body) = definition.NotificationType switch
        {
            "AdministrationPasswordReset" => (
                "Passwort für Ihr Administrationskonto zurücksetzen",
                "Guten Tag,\r\n\r\nfür Ihr Administrationskonto wurde ein Link zum Zurücksetzen des Passworts angefordert.\r\n\r\n" +
                "Öffnen Sie den folgenden einmalig gültigen Link:\r\n{{Link}}\r\n\r\n" +
                "Der Link ist 60 Minuten gültig und kann nur einmal verwendet werden.\r\n\r\n" +
                "Wenn Sie diese Anforderung nicht gestellt haben, ignorieren Sie diese Nachricht."),
            "AdministrationInvitation" => (
                "Einladung zum Administrationskonto",
                "Guten Tag,\r\n\r\nSie wurden eingeladen, ein Administrationskonto bei {{Organisation}} zu erhalten.\r\n\r\n" +
                "Öffnen Sie den folgenden einmalig gültigen Link:\r\n{{Link}}\r\n\r\n" +
                "Der Link ist 7 Tage gültig und kann nur einmal verwendet werden.\r\n\r\n" +
                "Wenn Sie keine Einladung erwarten, ignorieren Sie diese Nachricht."),
            "MemberPasswordReset" => (
                "Passwort für Ihren Mitgliederzugang zurücksetzen",
                "Guten Tag,\r\n\r\nfür Ihr Mitgliederkonto wurde ein Link zum Zurücksetzen des Passworts angefordert.\r\n\r\n" +
                "Öffnen Sie den folgenden einmalig gültigen Link:\r\n{{Link}}\r\n\r\n" +
                "Der Link ist 60 Minuten gültig und kann nur einmal verwendet werden.\r\n\r\n" +
                "Wenn Sie diese Anforderung nicht gestellt haben, ignorieren Sie diese Nachricht."),
            "MemberInvitation" => (
                "Einladung zum Mitgliederzugang",
                "Sie wurden zu einem persönlichen Mitgliederzugang eingeladen.\r\n\r\nÖffnen Sie den folgenden einmalig gültigen Link:\r\n{{Link}}\r\n\r\nWenn Sie keine Einladung erwarten, ignorieren Sie diese Nachricht."),
            "PortalMessageNotification" => (
                "{{Betreff}}",
                "Sie haben eine neue Nachricht im Mitgliederbereich:\r\n\r\n{{Nachricht}}"),
            "AdmissionSubmissionConfirmation" => (
                "Bestätigung Ihres Mitgliedsantrags",
                "Guten Tag,\r\n\r\nwir haben Ihren Mitgliedsantrag bei {{Organisation}} erhalten und prüfen ihn.\r\nVorgangsnummer: {{Vorgangsnummer}}\r\n\r\nMit freundlichen Grüßen\r\n{{Organisation}}"),
            "AdmissionApproval" => (
                "Ihre Aufnahme als Mitglied bei {{Organisation}}",
                "Guten Tag,\r\n\r\nIhre Aufnahme als Mitglied bei {{Organisation}} wurde bestätigt.\r\n\r\n" +
                "Name: {{Name}}\r\nVorname: {{Vorname}}\r\nMitgliedsnummer: {{Mitgliedsnummer}}\r\n" +
                "Beitrag: {{Beitrag}}\r\nAbteilungen: {{Abteilungen}}\r\nMandatsreferenz: {{Mandatsreferenz}}\r\n\r\nMit freundlichen Grüßen\r\n{{Organisation}}"),
            "CourseConfirmationRequest" => (
                "Bitte bestätigen Sie Ihre Kursanmeldung",
                "Guten Tag {{Name}},\r\n\r\nbitte bestätigen Sie Ihre Anmeldung für den Kurs „{{Kurs}}“.\r\n" +
                "Der Link ist eine Stunde gültig: {{Link}}\r\n\r\nMit freundlichen Grüßen\r\n{{Organisation}}"),
            "CourseWaitlistRegistration" => (
                "Kursanmeldung auf der Warteliste",
                "Guten Tag {{Name}},\r\n\r\n der Kurs „{{Kurs}}“ ist derzeit ausgebucht. Sie wurden auf die Warteliste aufgenommen und erhalten eine Nachricht, sobald ein Platz frei wird.\r\n\r\n" +
                "Mit freundlichen Grüßen\r\n{{Organisation}}"),
            "CourseRegistrationConfirmed" => (
                "Kursanmeldung bestätigt",
                "Guten Tag {{Name}},\r\n\r\nIhre Anmeldung für den Kurs „{{Kurs}}“ ist bestätigt.\r\n" +
                "Teilnahmegebühr: {{Kursgebühr}}\r\n\r\n{{Organisation}}"),
            "CourseWaitlistOffer" => (
                "Nachrücken: Platz im Kurs verfügbar",
                "Guten Tag {{Name}},\r\n\r\nfür den Kurs „{{Kurs}}“ ist ein Platz frei geworden. Bitte bestätigen Sie den Platz innerhalb von 24 Stunden: {{Link}}\r\n\r\n{{Organisation}}"),
            "CourseCancellation" => (
                "Stornobestätigung Kursanmeldung",
                "Guten Tag {{Name}},\r\n\r\nIhre Anmeldung für den Kurs „{{Kurs}}“ wurde storniert.\r\nStornobetrag: {{Stornobetrag}}\r\n\r\n{{Organisation}}"),
            "EventInvitation" => (
                "Einladung: {{Termin}}",
                "Sie sind eingeladen: {{Termin}}\r\n\r\nBeginn: {{Beginn}}\r\nEnde: {{Ende}}\r\nOrt: {{Ort}}\r\n\r\n" +
                "Im Mitgliederbereich können Sie zu- oder absagen:\r\n{{Link}}\r\n\r\nDer Termin ist zusätzlich als Kalenderdatei angehängt."),
            "ContributionPreNotification" => (
                "Vorabinformation zum Beitragslauf {{Beitragsjahr}}",
                "Sehr geehrte Damen und Herren, für den Beitragslauf {{Beitragsjahr}} sind folgende Beiträge vorgesehen:\r\n{{Positionen}}\r\n" +
                "Gesamtsumme: {{Gesamtsumme}}\r\nGeplantes Einzugsdatum: {{Einzugsdatum}}\r\nDie Lastschrift wird von Ihrem hinterlegten Konto eingezogen."),
            _ => ("Benachrichtigung", "Standardtext")
        };
        return (EmailPlaceholderRenderer.Render(subject, values), EmailPlaceholderRenderer.Render(body, values));
    }
}

/// <summary>Erzeugt und befüllt Platzhalterwerte für Systembenachrichtigungen.</summary>
public static class NotificationPlaceholderValues
{
    /// <summary>Legt eine leere Wertemenge mit dem Namen der Organisation an.</summary>
    public static Dictionary<string, string> Create(string organizationName, string? email = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Vorname"] = "", ["Nachname"] = "", ["Name"] = "", ["Firma"] = "",
            ["Mitgliedsnummer"] = "", ["E-Mail"] = email ?? "", ["Organisation"] = organizationName
        };
        return values;
    }

    /// <summary>Übernimmt die Stammdaten eines Mitglieds in die Platzhalterwerte.</summary>
    public static void SetMember(Dictionary<string, string> values, Member member)
    {
        values["Vorname"] = member.FirstName ?? "";
        values["Nachname"] = member.LastName ?? "";
        values["Firma"] = member.CompanyName ?? "";
        values["Mitgliedsnummer"] = member.MemberNumber?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
        values["E-Mail"] = member.PrimaryEmail ?? values.GetValueOrDefault("E-Mail", "");
        values["Name"] = member.MemberType == "Company" && !string.IsNullOrWhiteSpace(member.CompanyName)
            ? member.CompanyName
            : string.Join(" ", new[] { member.FirstName, member.LastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
        if (string.IsNullOrWhiteSpace(values["Name"])) values["Name"] = member.CompanyName ?? values["E-Mail"];
    }

    /// <summary>Übernimmt Personen- oder Firmendaten in die Platzhalterwerte.</summary>
    public static void SetPerson(Dictionary<string, string> values, string? firstName, string? lastName,
        string? companyName, string? email, string? memberNumber = null, string? displayName = null)
    {
        values["Vorname"] = firstName ?? "";
        values["Nachname"] = lastName ?? "";
        values["Firma"] = companyName ?? "";
        values["Mitgliedsnummer"] = memberNumber ?? "";
        values["E-Mail"] = email ?? values.GetValueOrDefault("E-Mail", "");
        values["Name"] = !string.IsNullOrWhiteSpace(displayName)
            ? displayName!
            : !string.IsNullOrWhiteSpace(companyName) && string.IsNullOrWhiteSpace(firstName) && string.IsNullOrWhiteSpace(lastName)
                ? companyName!
                : string.Join(" ", new[] { firstName, lastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
        if (string.IsNullOrWhiteSpace(values["Name"])) values["Name"] = companyName ?? values["E-Mail"];
    }
}

/// <summary>Verwaltet Zuordnungen von E-Mail-Vorlagen zu Systembenachrichtigungen und ihren Versandinhalt.</summary>
public interface INotificationEmailService
{
    /// <summary>Liefert den Katalog der Benachrichtigungsarten samt aktueller Vorlagenzuordnung.</summary>
    Task<IReadOnlyList<NotificationEmailTemplateResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Ordnet einer Benachrichtigungsart eine aktive Vorlage zu oder entfernt die Zuordnung.</summary>
    Task<NotificationEmailTemplateResponse> AssignAsync(Guid organizationId, Guid actorId, string notificationType,
        NotificationEmailTemplateRequest request, CancellationToken cancellationToken);

    /// <summary>Rendert die zugeordnete Vorlage oder den Standardtext mit festen Beispieldaten.</summary>
    Task<NotificationEmailPreviewResponse> PreviewAsync(Guid organizationId, string notificationType, CancellationToken cancellationToken);

    /// <summary>Liefert den zu versendenden Betreff und Text mit Vorlage oder eingebautem Standardtext.</summary>
    Task<(string Subject, string Body)> ResolveAsync(Guid organizationId, string notificationType,
        IReadOnlyDictionary<string, string> values, string defaultSubject, string defaultBody, CancellationToken cancellationToken);
}

/// <summary>Prüft Zuordnungen, schützt referenzierte Vorlagen und löst Benachrichtigungsinhalte auf.</summary>
public sealed class NotificationEmailService(WeVereinDbContext db) : INotificationEmailService
{
    /// <summary>Listet alle Benachrichtigungsarten mit Platzhaltern und aktueller Zuordnung.</summary>
    public async Task<IReadOnlyList<NotificationEmailTemplateResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var assignments = await db.NotificationEmailTemplates.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var templateIds = assignments.Select(item => item.EmailTemplateId).Distinct().ToArray();
        var templateNames = templateIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.EmailTemplates.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && templateIds.Contains(item.EmailTemplateId))
                .ToDictionaryAsync(item => item.EmailTemplateId, item => item.Name, cancellationToken);
        var assignmentByType = assignments.ToDictionary(item => item.NotificationType, StringComparer.Ordinal);
        return NotificationEmailCatalog.All.Select(definition =>
        {
            assignmentByType.TryGetValue(definition.NotificationType, out var assignment);
            var templateName = assignment is not null ? templateNames.GetValueOrDefault(assignment.EmailTemplateId) : null;
            return ToResponse(definition, assignment?.EmailTemplateId, templateName);
        }).ToArray();
    }

    /// <summary>Prüft Vorlage und Platzhalter einer Benachrichtigungsart und speichert oder entfernt die Zuordnung.</summary>
    public async Task<NotificationEmailTemplateResponse> AssignAsync(Guid organizationId, Guid actorId, string notificationType,
        NotificationEmailTemplateRequest request, CancellationToken cancellationToken)
    {
        var definition = GetDefinition(notificationType);
        var existing = await db.NotificationEmailTemplates.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.NotificationType == definition.NotificationType, cancellationToken);
        if (request.EmailTemplateId is null || request.EmailTemplateId == Guid.Empty)
        {
            if (existing is not null)
            {
                var oldName = await db.EmailTemplates.AsNoTracking().Where(item =>
                        item.OrganizationId == organizationId && item.EmailTemplateId == existing.EmailTemplateId)
                    .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Unbekannte Vorlage";
                db.NotificationEmailTemplates.Remove(existing);
                Audit(organizationId, actorId, existing.NotificationEmailTemplateId, "NotificationEmailTemplateRemoved",
                    $"Benachrichtigungsvorlage entfernt: {definition.DisplayName} – {oldName}");
                await db.SaveChangesAsync(cancellationToken);
            }
            return ToResponse(definition, null, null);
        }
        var template = await db.EmailTemplates.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.EmailTemplateId == request.EmailTemplateId.Value, cancellationToken)
            ?? throw new ArgumentException("Die gewählte Vorlage ist nicht verfügbar.");
        if (!template.IsActive) throw new ArgumentException("Die gewählte Vorlage ist deaktiviert.");
        NotificationEmailCatalog.ValidateForNotification(definition, template.Subject, template.Body);
        var now = DateTimeOffset.UtcNow;
        if (existing is null)
        {
            existing = new NotificationEmailTemplate
            {
                NotificationEmailTemplateId = Guid.NewGuid(), OrganizationId = organizationId,
                NotificationType = definition.NotificationType, EmailTemplateId = template.EmailTemplateId,
                CreatedAt = now, UpdatedAt = now
            };
            db.NotificationEmailTemplates.Add(existing);
        }
        else
        {
            existing.EmailTemplateId = template.EmailTemplateId;
            existing.UpdatedAt = now;
        }
        Audit(organizationId, actorId, existing.NotificationEmailTemplateId, "NotificationEmailTemplateAssigned",
            $"Benachrichtigungsvorlage zugeordnet: {definition.DisplayName} – {template.Name}");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(definition, template.EmailTemplateId, template.Name);
    }

    /// <summary>Zeigt die gerenderte Vorschau der Zuordnung oder des Standardtexts mit Beispieldaten.</summary>
    public async Task<NotificationEmailPreviewResponse> PreviewAsync(Guid organizationId, string notificationType,
        CancellationToken cancellationToken)
    {
        var definition = GetDefinition(notificationType);
        var organizationName = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var values = EmailPlaceholderRenderer.ExampleValues(organizationName);
        var template = await ActiveTemplateAsync(organizationId, definition.NotificationType, cancellationToken);
        if (template is not null)
            return new NotificationEmailPreviewResponse(
                EmailPlaceholderRenderer.Render(template.Subject, values),
                EmailPlaceholderRenderer.Render(template.Body, values), true);
        var defaults = NotificationEmailCatalog.DefaultPreview(definition, values);
        return new NotificationEmailPreviewResponse(defaults.Subject, defaults.Body, false);
    }

    /// <summary>Löst beim Versand die aktive Vorlage der Benachrichtigungsart auf oder fällt auf den Standardtext zurück.</summary>
    public async Task<(string Subject, string Body)> ResolveAsync(Guid organizationId, string notificationType,
        IReadOnlyDictionary<string, string> values, string defaultSubject, string defaultBody, CancellationToken cancellationToken)
    {
        var definition = GetDefinition(notificationType);
        var template = await ActiveTemplateAsync(organizationId, definition.NotificationType, cancellationToken);
        if (template is null) return (defaultSubject, defaultBody);
        return (EmailPlaceholderRenderer.Render(template.Subject, values),
            EmailPlaceholderRenderer.Render(template.Body, values));
    }

    /// <summary>Ermittelt die aktive zugeordnete Vorlage einer Organisation und Benachrichtigungsart.</summary>
    private async Task<EmailTemplate?> ActiveTemplateAsync(Guid organizationId, string notificationType,
        CancellationToken cancellationToken) =>
        await (from assignment in db.NotificationEmailTemplates.AsNoTracking()
               join template in db.EmailTemplates.AsNoTracking()
                   on assignment.EmailTemplateId equals template.EmailTemplateId
               where assignment.OrganizationId == organizationId &&
                     assignment.NotificationType == notificationType &&
                     template.OrganizationId == organizationId && template.IsActive
               select template).SingleOrDefaultAsync(cancellationToken);

    /// <summary>Löst einen festen Benachrichtigungsschlüssel auf oder lehnt unbekannte Werte ab.</summary>
    private static NotificationTypeDefinition GetDefinition(string notificationType) =>
        NotificationEmailCatalog.TryGet(notificationType, out var definition)
            ? definition
            : throw new ArgumentException("Die Benachrichtigungsart wird nicht unterstützt.");

    /// <summary>Baut die Katalogantwort mit Anzeige- und Platzhalterangaben für die Oberfläche.</summary>
    private static NotificationEmailTemplateResponse ToResponse(NotificationTypeDefinition definition,
        Guid? emailTemplateId, string? emailTemplateName) =>
        new(definition.NotificationType, definition.DisplayName, definition.Module,
            NotificationEmailCatalog.AllowedPlaceholders(definition), definition.RequiredBodyPlaceholders,
            emailTemplateId, emailTemplateName);

    /// <summary>Erfasst eine Zuordnungsänderung ohne Nachrichtentexte im Änderungsprotokoll.</summary>
    private void Audit(Guid organizationId, Guid actorId, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "NotificationEmailTemplate", EntityId = entityId, Action = action,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = summary
        });
}
