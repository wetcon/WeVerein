using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Prüft und ersetzt die zulässigen Platzhalter in E-Mail-Vorlagen und Kampagnen.</summary>
internal static partial class EmailPlaceholderRenderer
{
    /// <summary>Enthält die Platzhalter, die in allen Vorlagen und Kampagnen zulässig sind.</summary>
    public static readonly string[] GeneralPlaceholders =
        ["Vorname", "Nachname", "Name", "Firma", "Mitgliedsnummer", "E-Mail", "Organisation"];

    /// <summary>Enthält die Platzhalter, die zusätzlich in automatisierten Nachrichten zulässig sind.</summary>
    public static readonly string[] AutomatedPlaceholders = ["Anlass", "Anlassdatum", "Jubiläumsjahre"];

    /// <summary>Enthält alle Platzhalter, die beim Pflegen einer Vorlage verwendet werden dürfen.</summary>
    public static readonly string[] TemplatePlaceholders = GeneralPlaceholders.Concat(AutomatedPlaceholders)
        .Concat(NotificationEmailCatalog.All.SelectMany(item => item.AdditionalPlaceholders))
        .Distinct(StringComparer.Ordinal).ToArray();

    [GeneratedRegex(@"\{\{([^{}]*)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();

    /// <summary>Lehnt unbekannte oder syntaktisch fehlerhafte Platzhalter für eine Verwendung ab.</summary>
    public static void Validate(string subject, string body, bool allowAutomatedPlaceholders) =>
        Validate(subject, body, allowAutomatedPlaceholders ? GeneralPlaceholders.Concat(AutomatedPlaceholders) : GeneralPlaceholders);

    /// <summary>Lehnt unbekannte oder syntaktisch fehlerhafte Platzhalter außerhalb der übergebenen Menge ab.</summary>
    public static void Validate(string subject, string body, IEnumerable<string> allowedPlaceholders)
    {
        var allowed = new HashSet<string>(allowedPlaceholders, StringComparer.Ordinal);
        foreach (var text in new[] { subject, body })
        {
            foreach (Match match in PlaceholderPattern().Matches(text))
            {
                var name = match.Groups[1].Value;
                if (!allowed.Contains(name))
                    throw new ArgumentException($"Der Platzhalter {{{{{name}}}}} wird nicht unterstützt.");
            }
            var rest = PlaceholderPattern().Replace(text, "");
            if (rest.Contains("{{", StringComparison.Ordinal) || rest.Contains("}}", StringComparison.Ordinal))
                throw new ArgumentException("Die Platzhalter sind syntaktisch ungültig.");
        }
    }

    /// <summary>Prüft eine Vorlage gegen alle Platzhalter, die in irgendeiner Verwendung zulässig sind.</summary>
    public static void ValidateTemplate(string subject, string body) => Validate(subject, body, TemplatePlaceholders);

    /// <summary>Ersetzt zulässige Platzhalter durch die übergebenen Werte; fehlende Werte werden leer.</summary>
    public static string Render(string text, IReadOnlyDictionary<string, string> values) =>
        PlaceholderPattern().Replace(text, match => values.TryGetValue(match.Groups[1].Value, out var value) ? value : "");

    /// <summary>Liefert die festen Beispieldaten für Vorlagen- und Kampagnenvorschauen.</summary>
    public static Dictionary<string, string> ExampleValues(string organizationName, bool automated = false)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Vorname"] = "Max", ["Nachname"] = "Mustermann", ["Name"] = "Max Mustermann",
            ["Firma"] = "Muster GmbH", ["Mitgliedsnummer"] = "12345",
            ["E-Mail"] = "max.mustermann@example.invalid", ["Organisation"] = organizationName
        };
        if (automated)
        {
            values["Anlass"] = "Geburtstag";
            values["Anlassdatum"] = "01.01.2026";
            values["Jubiläumsjahre"] = "10";
        }
        else
        {
            values["Anlass"] = "";
            values["Anlassdatum"] = "";
            values["Jubiläumsjahre"] = "";
        }
        values["Link"] = "https://example.invalid/beispiel";
        values["Betreff"] = "Beispielbetreff";
        values["Nachricht"] = "Beispielnachricht";
        values["Vorgangsnummer"] = "ANT-2026-0001";
        values["Beitrag"] = "50,00 €";
        values["Abteilungen"] = "Fußball, Tennis";
        values["Mandatsreferenz"] = "MND-12345";
        values["Kurs"] = "Beispielkurs";
        values["Kursgebühr"] = "50,00 €";
        values["Stornobetrag"] = "10,00 €";
        values["Termin"] = "Vereinsabend";
        values["Beginn"] = "01.01.2026 18:00";
        values["Ende"] = "01.01.2026 20:00";
        values["Ort"] = "Vereinsheim";
        values["Beitragsjahr"] = "2026";
        values["Positionen"] = "Max Mustermann – Hauptverein: 50,00 €";
        values["Gesamtsumme"] = "50,00 €";
        values["Einzugsdatum"] = "01.02.2026";
        return values;
    }
}

/// <summary>Verwaltet E-Mail-Vorlagen mit Platzhalterprüfung, Vorschau und Referenzschutz.</summary>
public interface IEmailTemplateService
{
    /// <summary>Listet alle Vorlagen der Organisation.</summary>
    Task<IReadOnlyList<EmailTemplateResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Liefert eine einzelne Vorlage der Organisation.</summary>
    Task<EmailTemplateResponse?> GetAsync(Guid organizationId, Guid templateId, CancellationToken cancellationToken);
    /// <summary>Legt eine Vorlage an.</summary>
    Task<EmailTemplateResponse> CreateAsync(Guid organizationId, Guid actorId, EmailTemplateRequest request, CancellationToken cancellationToken);
    /// <summary>Ändert eine Vorlage.</summary>
    Task<EmailTemplateResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid templateId, EmailTemplateRequest request, CancellationToken cancellationToken);
    /// <summary>Löscht eine nicht referenzierte Vorlage.</summary>
    Task<bool> DeleteAsync(Guid organizationId, Guid actorId, Guid templateId, CancellationToken cancellationToken);
    /// <summary>Renderer Betreff und Text mit Beispieldaten, ohne zu speichern oder zu senden.</summary>
    Task<EmailTemplatePreviewResponse> PreviewAsync(Guid organizationId, EmailTemplatePreviewRequest request, CancellationToken cancellationToken);
}

/// <summary>Speichert und prüft organisationsgebundene E-Mail-Vorlagen.</summary>
public sealed class EmailTemplateService(WeVereinDbContext db) : IEmailTemplateService
{
    /// <summary>Liefert alle Vorlagen der Organisation alphabetisch.</summary>
    public async Task<IReadOnlyList<EmailTemplateResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken) =>
        (await db.EmailTemplates.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name).ThenBy(item => item.EmailTemplateId).ToListAsync(cancellationToken))
        .Select(ToResponse).ToArray();

    /// <summary>Liefert eine Vorlage innerhalb der Organisation.</summary>
    public async Task<EmailTemplateResponse?> GetAsync(Guid organizationId, Guid templateId, CancellationToken cancellationToken)
    {
        var item = await db.EmailTemplates.AsNoTracking().SingleOrDefaultAsync(
            template => template.OrganizationId == organizationId && template.EmailTemplateId == templateId, cancellationToken);
        return item is null ? null : ToResponse(item);
    }

    /// <summary>Validiert und speichert eine neue Vorlage.</summary>
    public async Task<EmailTemplateResponse> CreateAsync(Guid organizationId, Guid actorId, EmailTemplateRequest request, CancellationToken cancellationToken)
    {
        var values = ValidateRequest(request);
        if (await db.EmailTemplates.AnyAsync(item => item.OrganizationId == organizationId &&
                item.Name.ToLower() == values.Name.ToLower(), cancellationToken))
            throw new ArgumentException("Eine Vorlage mit diesem Namen existiert bereits.");
        var now = DateTimeOffset.UtcNow;
        var template = new EmailTemplate
        {
            EmailTemplateId = Guid.NewGuid(), OrganizationId = organizationId, Name = values.Name,
            Subject = values.Subject, Body = values.Body, IsActive = request.IsActive ?? true,
            CreatedAt = now, UpdatedAt = now
        };
        db.EmailTemplates.Add(template);
        Audit(organizationId, actorId, template.EmailTemplateId, "EmailTemplateCreated", $"Vorlage angelegt: {template.Name}");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(template);
    }

    /// <summary>Validiert und ändert eine bestehende Vorlage inklusive Deaktivierungsschutz.</summary>
    public async Task<EmailTemplateResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid templateId, EmailTemplateRequest request, CancellationToken cancellationToken)
    {
        var template = await db.EmailTemplates.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.EmailTemplateId == templateId, cancellationToken);
        if (template is null) return null;
        var values = ValidateRequest(new EmailTemplateRequest
        {
            Name = request.Name ?? template.Name, Subject = request.Subject ?? template.Subject,
            Body = request.Body ?? template.Body, IsActive = request.IsActive ?? template.IsActive
        });
        if (await db.EmailTemplates.AnyAsync(item => item.OrganizationId == organizationId &&
                item.EmailTemplateId != templateId && item.Name.ToLower() == values.Name.ToLower(), cancellationToken))
            throw new ArgumentException("Eine Vorlage mit diesem Namen existiert bereits.");
        var assignedNotificationTypes = await db.NotificationEmailTemplates.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.EmailTemplateId == templateId)
            .Select(item => item.NotificationType).ToListAsync(cancellationToken);
        if (template.IsActive && values.IsActive == false &&
            await db.AutomatedEmailRules.AnyAsync(rule => rule.OrganizationId == organizationId &&
                rule.TemplateId == templateId && rule.IsActive, cancellationToken))
            throw new ArgumentException("Die Vorlage wird von einer aktiven Automatisierungsregel verwendet und kann nicht deaktiviert werden.");
        if (template.IsActive && values.IsActive == false && assignedNotificationTypes.Count > 0)
            throw new ArgumentException("Die Vorlage wird für Benachrichtigungen verwendet und kann nicht deaktiviert werden.");
        foreach (var notificationType in assignedNotificationTypes)
        {
            if (NotificationEmailCatalog.TryGet(notificationType, out var definition))
                NotificationEmailCatalog.ValidateForNotification(definition, values.Subject, values.Body);
        }
        var changes = new List<string>();
        if (template.Name != values.Name) { template.Name = values.Name; changes.Add("Name"); }
        if (template.Subject != values.Subject) { template.Subject = values.Subject; changes.Add("Subject"); }
        if (template.Body != values.Body) { template.Body = values.Body; changes.Add("Body"); }
        if (template.IsActive != values.IsActive) { template.IsActive = values.IsActive; changes.Add("IsActive"); }
        template.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(organizationId, actorId, templateId, "EmailTemplateUpdated",
            changes.Count == 0 ? "Vorlage unverändert" : $"Vorlage geändert: {string.Join(", ", changes)}");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(template);
    }

    /// <summary>Löscht eine Vorlage; Kampagnen werden entkoppelt, Automatisierungsregeln schützen vor Löschen.</summary>
    public async Task<bool> DeleteAsync(Guid organizationId, Guid actorId, Guid templateId, CancellationToken cancellationToken)
    {
        var template = await db.EmailTemplates.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.EmailTemplateId == templateId, cancellationToken);
        if (template is null) return false;
        if (await db.AutomatedEmailRules.AnyAsync(item => item.OrganizationId == organizationId && item.TemplateId == templateId, cancellationToken))
            throw new ArgumentException("Die Vorlage wird von einer Automatisierungsregel verwendet und kann nicht gelöscht werden.");
        if (await db.NotificationEmailTemplates.AnyAsync(item =>
                item.OrganizationId == organizationId && item.EmailTemplateId == templateId, cancellationToken))
            throw new ArgumentException("Die Vorlage wird für Benachrichtigungen verwendet und kann nicht gelöscht werden.");
        var linkedCampaigns = await db.EmailCampaigns.Where(item =>
            item.OrganizationId == organizationId && item.EmailTemplateId == templateId).ToListAsync(cancellationToken);
        foreach (var campaign in linkedCampaigns)
        {
            campaign.EmailTemplateId = null;
            campaign.UpdatedAt = DateTimeOffset.UtcNow;
        }
        db.EmailTemplates.Remove(template);
        Audit(organizationId, actorId, templateId, "EmailTemplateDeleted", "Vorlage gelöscht");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Validiert Platzhalter und liefert die Vorschau mit Beispieldaten.</summary>
    public async Task<EmailTemplatePreviewResponse> PreviewAsync(Guid organizationId, EmailTemplatePreviewRequest request, CancellationToken cancellationToken)
    {
        var subject = request.Subject ?? "";
        var body = request.Body ?? "";
        if (subject.Length > 500 || body.Length > 20000) throw new ArgumentException("Betreff oder Text überschreiten die zulässige Länge.");
        EmailPlaceholderRenderer.ValidateTemplate(subject, body);
        var organization = await db.Organizations.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        var values = EmailPlaceholderRenderer.ExampleValues(organization?.Name ?? "Verein", automated: true);
        return new EmailTemplatePreviewResponse(
            EmailPlaceholderRenderer.Render(subject, values), EmailPlaceholderRenderer.Render(body, values));
    }

    private static (string Name, string Subject, string Body, bool IsActive) ValidateRequest(EmailTemplateRequest request)
    {
        var name = request.Name?.Trim() ?? "";
        var subject = request.Subject?.Trim() ?? "";
        var body = request.Body ?? "";
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            throw new ArgumentException("Der Vorlagenname ist erforderlich und darf höchstens 200 Zeichen lang sein.");
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 500)
            throw new ArgumentException("Der Betreff ist erforderlich und darf höchstens 500 Zeichen lang sein.");
        if (string.IsNullOrWhiteSpace(body) || body.Length > 20000)
            throw new ArgumentException("Der Nachrichtentext ist erforderlich und darf höchstens 20.000 Zeichen lang sein.");
        EmailPlaceholderRenderer.ValidateTemplate(subject, body);
        return (name, subject, body, request.IsActive ?? true);
    }

    private void Audit(Guid organizationId, Guid actorId, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "EmailTemplate", EntityId = entityId, Action = action,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = summary
        });

    private static EmailTemplateResponse ToResponse(EmailTemplate item) =>
        new(item.EmailTemplateId, item.Name, item.Subject, item.Body, item.IsActive, item.CreatedAt, item.UpdatedAt);
}

/// <summary>Verwaltet Serien-E-Mails, Empfängervorschau, Versand und geplante Verarbeitung.</summary>
public interface IEmailCampaignService
{
    /// <summary>Listet Kampagnen der Organisation.</summary>
    Task<IReadOnlyList<EmailCampaignResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Liefert eine Kampagne der Organisation.</summary>
    Task<EmailCampaignResponse?> GetAsync(Guid organizationId, Guid campaignId, CancellationToken cancellationToken);
    /// <summary>Legt eine Kampagne an.</summary>
    Task<EmailCampaignResponse> CreateAsync(Guid organizationId, Guid actorId, EmailCampaignRequest request, CancellationToken cancellationToken);
    /// <summary>Ändert eine Kampagne im Entwurfs- oder geplanten Zustand.</summary>
    Task<EmailCampaignResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid campaignId, EmailCampaignRequest request, CancellationToken cancellationToken);
    /// <summary>Löscht eine Kampagne der Organisation und protokolliert die Löschung.</summary>
    Task<bool> DeleteAsync(Guid organizationId, Guid actorId, Guid campaignId, CancellationToken cancellationToken);
    /// <summary>Ermittelt Empfängerzahl, übersprungene Empfänger und gerenderte Vorschauwerte.</summary>
    Task<EmailCampaignPreviewResponse> PreviewAsync(Guid organizationId, Guid campaignId, CancellationToken cancellationToken);
    /// <summary>Plant oder sendet eine bestätigte Kampagne und wiederholt nur fehlgeschlagene Empfänger.</summary>
    Task<EmailCampaignResponse> SendAsync(Guid organizationId, Guid actorId, Guid campaignId, bool confirmed, CancellationToken cancellationToken);
    /// <summary>Verarbeitet fällige geplante Kampagnen der Organisation.</summary>
    Task ProcessDueAsync(Guid organizationId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Führt Serienversand, Empfängerauflösung und Protokollierung je Empfänger aus.</summary>
public sealed class EmailCampaignService(
    WeVereinDbContext db,
    ISmtpSettingsService smtpSettings,
    IEmailSender emailSender) : IEmailCampaignService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Listet Kampagnen mit Vorlagennamen und Empfängerfilter.</summary>
    public async Task<IReadOnlyList<EmailCampaignResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var templates = await db.EmailTemplates.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .ToDictionaryAsync(item => item.EmailTemplateId, item => item.Name, cancellationToken);
        var items = await db.EmailCampaigns.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.UpdatedAt).ThenBy(item => item.EmailCampaignId).ToListAsync(cancellationToken);
        return items.Select(item => ToResponse(item, item.EmailTemplateId is { } id ? templates.GetValueOrDefault(id) : null)).ToArray();
    }

    /// <summary>Liefert eine Kampagne samt Vorlagenname.</summary>
    public async Task<EmailCampaignResponse?> GetAsync(Guid organizationId, Guid campaignId, CancellationToken cancellationToken)
    {
        var item = await db.EmailCampaigns.AsNoTracking().SingleOrDefaultAsync(
            campaign => campaign.OrganizationId == organizationId && campaign.EmailCampaignId == campaignId, cancellationToken);
        if (item is null) return null;
        var templateName = item.EmailTemplateId is { } templateId
            ? await db.EmailTemplates.AsNoTracking().Where(template => template.OrganizationId == organizationId && template.EmailTemplateId == templateId)
                .Select(template => template.Name).SingleOrDefaultAsync(cancellationToken)
            : null;
        return ToResponse(item, templateName);
    }

    /// <summary>Validiert und speichert eine neue Kampagne als Entwurf.</summary>
    public async Task<EmailCampaignResponse> CreateAsync(Guid organizationId, Guid actorId, EmailCampaignRequest request, CancellationToken cancellationToken)
    {
        var values = await ValidateRequestAsync(organizationId, request, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var campaign = new EmailCampaign
        {
            EmailCampaignId = Guid.NewGuid(), OrganizationId = organizationId, Name = values.Name,
            EmailTemplateId = values.TemplateId, Subject = values.Subject, Body = values.Body,
            RecipientFilter = JsonSerializer.Serialize(values.Filter, JsonOptions), CreatedBy = actorId,
            ScheduledAt = request.ScheduledAt, Status = "Draft", CreatedAt = now, UpdatedAt = now
        };
        db.EmailCampaigns.Add(campaign);
        Audit(organizationId, actorId, campaign.EmailCampaignId, "EmailCampaignCreated", $"Kampagne angelegt: {campaign.Name}");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(campaign, values.TemplateName);
    }

    /// <summary>Ändert eine Kampagne vor dem Versand.</summary>
    public async Task<EmailCampaignResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid campaignId, EmailCampaignRequest request, CancellationToken cancellationToken)
    {
        var campaign = await db.EmailCampaigns.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.EmailCampaignId == campaignId, cancellationToken);
        if (campaign is null) return null;
        if (campaign.Status is not ("Draft" or "Scheduled"))
            throw new ArgumentException("Nur Entwürfe oder geplante Kampagnen können geändert werden.");
        var merged = new EmailCampaignRequest
        {
            Name = request.Name ?? campaign.Name, EmailTemplateId = request.EmailTemplateId ?? campaign.EmailTemplateId,
            Subject = request.Subject ?? campaign.Subject, Body = request.Body ?? campaign.Body,
            RecipientFilter = request.RecipientFilter ?? DeserializeFilter(campaign.RecipientFilter),
            ScheduledAt = request.ScheduledAt ?? campaign.ScheduledAt
        };
        var values = await ValidateRequestAsync(organizationId, merged, cancellationToken);
        campaign.Name = values.Name;
        campaign.EmailTemplateId = values.TemplateId;
        campaign.Subject = values.Subject;
        campaign.Body = values.Body;
        campaign.RecipientFilter = JsonSerializer.Serialize(values.Filter, JsonOptions);
        campaign.ScheduledAt = merged.ScheduledAt;
        if (campaign.Status == "Draft" && campaign.ScheduledAt is not null && campaign.ScheduledAt > DateTimeOffset.UtcNow)
            campaign.Status = "Scheduled";
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(organizationId, actorId, campaignId, "EmailCampaignUpdated", $"Kampagne geändert: {campaign.Name}");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(campaign, values.TemplateName);
    }

    /// <summary>Löscht eine Kampagne unabhängig vom Status; vorhandene Email-Logs bleiben erhalten.</summary>
    public async Task<bool> DeleteAsync(Guid organizationId, Guid actorId, Guid campaignId, CancellationToken cancellationToken)
    {
        var campaign = await db.EmailCampaigns.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.EmailCampaignId == campaignId, cancellationToken);
        if (campaign is null) return false;
        db.EmailCampaigns.Remove(campaign);
        Audit(organizationId, actorId, campaignId, "EmailCampaignDeleted", $"Kampagne gelöscht: {campaign.Name}");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Liefert die Empfänger- und Textvorschau ohne Versand.</summary>
    public async Task<EmailCampaignPreviewResponse> PreviewAsync(Guid organizationId, Guid campaignId, CancellationToken cancellationToken)
    {
        var campaign = await db.EmailCampaigns.AsNoTracking().SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.EmailCampaignId == campaignId, cancellationToken)
            ?? throw new KeyNotFoundException("Kampagne nicht gefunden.");
        var organization = await db.Organizations.AsNoTracking().SingleAsync(item => item.OrganizationId == organizationId, cancellationToken);
        var (recipients, skipped) = await ResolveRecipientsAsync(organizationId, DeserializeFilter(campaign.RecipientFilter), cancellationToken);
        var previewRecipient = recipients.FirstOrDefault();
        var values = previewRecipient is null
            ? EmailPlaceholderRenderer.ExampleValues(organization.Name)
            : await RecipientValuesAsync(organizationId, organization.Name, previewRecipient, cancellationToken);
        return new EmailCampaignPreviewResponse(recipients.Count, skipped.Count,
            recipients.Select(item => new EmailCampaignRecipientPreview(item.Id, item.Name, item.Email, item.Source)).ToArray(),
            skipped,
            EmailPlaceholderRenderer.Render(campaign.Subject, values),
            EmailPlaceholderRenderer.Render(campaign.Body, values));
    }

    /// <summary>Plant eine bestätigte Kampagne oder sendet sie sofort aus.</summary>
    public async Task<EmailCampaignResponse> SendAsync(Guid organizationId, Guid actorId, Guid campaignId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Der Versand muss ausdrücklich bestätigt werden.");
        var campaign = await db.EmailCampaigns.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.EmailCampaignId == campaignId, cancellationToken)
            ?? throw new KeyNotFoundException("Kampagne nicht gefunden.");
        if (campaign.Status is "Sending") throw new ArgumentException("Die Kampagne wird bereits verarbeitet.");
        if (campaign.ScheduledAt is { } scheduled && scheduled > DateTimeOffset.UtcNow && campaign.Status is "Draft" or "Scheduled")
        {
            campaign.Status = "Scheduled";
            campaign.UpdatedAt = DateTimeOffset.UtcNow;
            Audit(organizationId, actorId, campaignId, "EmailCampaignScheduled", $"Kampagne geplant: {campaign.Name}");
            await db.SaveChangesAsync(cancellationToken);
            var templateName = campaign.EmailTemplateId is { } id
                ? await db.EmailTemplates.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.EmailTemplateId == id)
                    .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) : null;
            return ToResponse(campaign, templateName);
        }
        var effective = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        if (!effective.IsComplete()) throw new SmtpConfigurationException("Die SMTP-Konfiguration ist unvollständig.");
        await SendInternalAsync(campaign, actorId, resendOnlyFailed: campaign.Status is "Sent" or "PartiallyFailed" or "Failed", cancellationToken);
        var updatedTemplateName = campaign.EmailTemplateId is { } templateId
            ? await db.EmailTemplates.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.EmailTemplateId == templateId)
                .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) : null;
        return ToResponse(campaign, updatedTemplateName);
    }

    /// <summary>Sendet fällige geplante Kampagnen der Organisation.</summary>
    public async Task ProcessDueAsync(Guid organizationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var due = await db.EmailCampaigns.Where(item => item.OrganizationId == organizationId &&
                item.Status == "Scheduled" && item.ScheduledAt != null && item.ScheduledAt <= now)
            .OrderBy(item => item.ScheduledAt).ToListAsync(cancellationToken);
        foreach (var campaign in due)
        {
            try
            {
                var effective = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
                if (!effective.IsComplete()) continue;
                await SendInternalAsync(campaign, campaign.CreatedBy, resendOnlyFailed: false, cancellationToken);
            }
            catch (SmtpConfigurationException) { /* Kampagne bleibt für den nächsten Lauf geplant. */ }
        }
    }

    /// <summary>Führt den eigentlichen Versand aus und schreibt je Empfänger einen EmailLog-Eintrag.</summary>
    private async Task SendInternalAsync(EmailCampaign campaign, Guid actorId, bool resendOnlyFailed, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().SingleAsync(item => item.OrganizationId == campaign.OrganizationId, cancellationToken);
        var (allRecipients, _) = await ResolveRecipientsAsync(campaign.OrganizationId, DeserializeFilter(campaign.RecipientFilter), cancellationToken);
        List<CampaignRecipient> recipients;
        if (resendOnlyFailed)
        {
            var logs = await db.EmailLogs.AsNoTracking().Where(item => item.OrganizationId == campaign.OrganizationId &&
                    item.Module == "communications" && item.RelatedEntityType == "EmailCampaign" && item.RelatedEntityId == campaign.EmailCampaignId)
                .OrderBy(item => item.SentAt).ThenBy(item => item.EmailLogId).ToListAsync(cancellationToken);
            var latest = logs.GroupBy(item => item.Recipient, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Last().Status, StringComparer.OrdinalIgnoreCase);
            recipients = allRecipients.Where(item => latest.TryGetValue(item.Email, out var status) && status == "Failed").ToList();
            if (recipients.Count == 0) throw new ArgumentException("Es gibt keine fehlgeschlagenen Empfänger für einen erneuten Versand.");
        }
        else recipients = allRecipients;
        if (recipients.Count == 0) throw new ArgumentException("Die Kampagne hat keine adressierbaren Empfänger.");
        campaign.Status = "Sending";
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        var success = 0;
        var failed = 0;
        foreach (var recipient in recipients)
        {
            var values = await RecipientValuesAsync(campaign.OrganizationId, organization.Name, recipient, cancellationToken);
            var subject = EmailPlaceholderRenderer.Render(campaign.Subject, values);
            var body = EmailPlaceholderRenderer.Render(campaign.Body, values);
            string status;
            string? error = null;
            try
            {
                await emailSender.SendAsync(campaign.OrganizationId, recipient.Email, subject, body, cancellationToken);
                status = "Sent"; success++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                status = "Failed"; failed++;
                error = Truncate(exception.Message, 1000);
            }
            db.EmailLogs.Add(new EmailLog
            {
                EmailLogId = Guid.NewGuid(), OrganizationId = campaign.OrganizationId, Module = "communications",
                Recipient = recipient.Email, Subject = subject, SentAt = DateTimeOffset.UtcNow, Status = status,
                RelatedEntityType = "EmailCampaign", RelatedEntityId = campaign.EmailCampaignId, Body = body, ErrorMessage = error
            });
        }
        campaign.Status = failed == 0 ? "Sent" : success == 0 ? "Failed" : "PartiallyFailed";
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(campaign.OrganizationId, actorId, campaign.EmailCampaignId, "EmailCampaignSent",
            $"Kampagne versendet: {campaign.Name} ({success} erfolgreich, {failed} fehlgeschlagen)");
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Validiert Kampagnenfelder, Vorlage und Empfängerfilter.</summary>
    private async Task<(string Name, Guid? TemplateId, string? TemplateName, string Subject, string Body, EmailRecipientFilter Filter)> ValidateRequestAsync(
        Guid organizationId, EmailCampaignRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) throw new ArgumentException("Der Kampagnenname ist erforderlich und darf höchstens 200 Zeichen lang sein.");
        var subject = request.Subject?.Trim() ?? "";
        var body = request.Body ?? "";
        string? templateName = null;
        if (request.EmailTemplateId is { } templateId)
        {
            var template = await db.EmailTemplates.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.EmailTemplateId == templateId, cancellationToken)
                ?? throw new ArgumentException("Die gewählte Vorlage ist nicht verfügbar.");
            if (!template.IsActive) throw new ArgumentException("Die gewählte Vorlage ist deaktiviert.");
            EmailPlaceholderRenderer.Validate(template.Subject, template.Body, allowAutomatedPlaceholders: false);
            templateName = template.Name;
            if (string.IsNullOrWhiteSpace(subject)) subject = template.Subject;
            if (string.IsNullOrWhiteSpace(body)) body = template.Body;
        }
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 500) throw new ArgumentException("Der Betreff ist erforderlich und darf höchstens 500 Zeichen lang sein.");
        if (string.IsNullOrWhiteSpace(body) || body.Length > 20000) throw new ArgumentException("Der Nachrichtentext ist erforderlich und darf höchstens 20.000 Zeichen lang sein.");
        EmailPlaceholderRenderer.Validate(subject, body, allowAutomatedPlaceholders: false);
        var filter = request.RecipientFilter ?? new EmailRecipientFilter();
        ValidateFilter(filter);
        return (name, request.EmailTemplateId, templateName, subject, body, filter);
    }

    /// <summary>Prüft, dass Empfängerfilter und ausdrückliche Auswahl nicht widersprüchlich gemischt werden.</summary>
    private static void ValidateFilter(EmailRecipientFilter filter)
    {
        if (filter.MemberIds is { Count: > 0 } && (filter.MemberStatus is not null || filter.MemberType is not null || filter.GroupId is not null))
            throw new ArgumentException("Ausdrückliche Mitgliedsauswahl und Mitgliedsfilter dürfen nicht gemischt werden.");
        if (filter.ContactIds is { Count: > 0 } && filter.ContactType is not null)
            throw new ArgumentException("Ausdrückliche Kontaktauswahl und Kontaktfilter dürfen nicht gemischt werden.");
        if (filter.MemberStatus is not null and not ("Active" or "Former")) throw new ArgumentException("Der Mitgliedsstatusfilter ist ungültig.");
        if (filter.MemberType is not null and not ("Person" or "Company")) throw new ArgumentException("Der Mitgliedstypfilter ist ungültig.");
        if (filter.ContactType is not null and not ("Person" or "Company")) throw new ArgumentException("Der Kontaktartfilter ist ungültig.");
        if (filter.Search?.Trim().Length > 200) throw new ArgumentException("Die Personensuche darf höchstens 200 Zeichen lang sein.");
    }

    /// <summary>Löst Mitglieder und Kontakte in deduplizierte, adressierbare Empfänger und übersprungene Einträge auf.</summary>
    private async Task<(List<CampaignRecipient> Recipients, List<EmailCampaignSkippedRecipient> Skipped)> ResolveRecipientsAsync(
        Guid organizationId, EmailRecipientFilter filter, CancellationToken cancellationToken)
    {
        var recipients = new List<CampaignRecipient>();
        var skipped = new List<EmailCampaignSkippedRecipient>();
        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasMemberExplicit = filter.MemberIds is { Count: > 0 };
        var hasContactExplicit = filter.ContactIds is { Count: > 0 };
        var hasMemberCriteria = filter.MemberStatus is not null || filter.MemberType is not null || filter.GroupId is not null;
        var hasContactCriteria = filter.ContactType is not null;
        var includeMembers = hasMemberExplicit || hasMemberCriteria || (!hasContactExplicit && !hasContactCriteria);
        var includeContacts = hasContactExplicit || hasContactCriteria || (!hasMemberExplicit && !hasMemberCriteria);
        if (includeMembers)
        {
            var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId && !item.IsDeleted).ToListAsync(cancellationToken);
            HashSet<Guid>? groupMembers = null;
            if (filter.GroupId is { } groupId)
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                groupMembers = (await db.GroupAssignments.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
                        item.GroupId == groupId && item.MemberId != null &&
                        (item.ValidFrom == null || item.ValidFrom <= today) && (item.ValidUntil == null || item.ValidUntil >= today))
                    .Select(item => item.MemberId!.Value).Distinct().ToListAsync(cancellationToken)).ToHashSet();
            }
            var selected = members.Where(member =>
                (!hasMemberExplicit || filter.MemberIds!.Contains(member.MemberId)) &&
                (filter.MemberStatus is null || member.Status == filter.MemberStatus) &&
                (filter.MemberType is null || member.MemberType == filter.MemberType) &&
                (groupMembers is null || groupMembers.Contains(member.MemberId)));
            var memberSearch = filter.Search?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(memberSearch))
                selected = selected.Where(member =>
                    (member.FirstName?.ToLowerInvariant().Contains(memberSearch) ?? false) ||
                    (member.LastName?.ToLowerInvariant().Contains(memberSearch) ?? false) ||
                    ((member.FirstName ?? "") + " " + (member.LastName ?? "")).ToLowerInvariant().Contains(memberSearch) ||
                    (member.CompanyName?.ToLowerInvariant().Contains(memberSearch) ?? false) ||
                    (member.PrimaryEmail?.ToLowerInvariant().Contains(memberSearch) ?? false));
            foreach (var member in selected.OrderBy(item => item.LastName).ThenBy(item => item.FirstName).ThenBy(item => item.MemberId))
                AddRecipient(new CampaignRecipientCandidate(member.MemberId, DisplayMemberName(member), member.PrimaryEmail?.Trim(),
                    "Mitglied", member.EmailConsentStatus), recipients, skipped, seenEmails);
        }
        if (includeContacts)
        {
            var contacts = await db.Contacts.AsNoTracking().Where(item => item.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var selected = contacts.Where(contact =>
                (!hasContactExplicit || filter.ContactIds!.Contains(contact.ContactId)) &&
                (filter.ContactType is null || contact.ContactType == filter.ContactType));
            var contactSearch = filter.Search?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(contactSearch))
                selected = selected.Where(contact =>
                    (contact.FirstName?.ToLowerInvariant().Contains(contactSearch) ?? false) ||
                    (contact.LastName?.ToLowerInvariant().Contains(contactSearch) ?? false) ||
                    ((contact.FirstName ?? "") + " " + (contact.LastName ?? "")).ToLowerInvariant().Contains(contactSearch) ||
                    (contact.CompanyName?.ToLowerInvariant().Contains(contactSearch) ?? false) ||
                    (contact.Email?.ToLowerInvariant().Contains(contactSearch) ?? false));
            foreach (var contact in selected.OrderBy(item => item.LastName).ThenBy(item => item.CompanyName).ThenBy(item => item.ContactId))
                AddRecipient(new CampaignRecipientCandidate(contact.ContactId, DisplayContactName(contact), contact.Email?.Trim(),
                    "Kontakt", contact.EmailConsentStatus), recipients, skipped, seenEmails);
        }
        return (recipients, skipped);
    }

    /// <summary>Fügt einen gültigen Empfänger hinzu oder dokumentiert den Ausschlussgrund.</summary>
    private static void AddRecipient(CampaignRecipientCandidate candidate, List<CampaignRecipient> recipients,
        List<EmailCampaignSkippedRecipient> skipped, HashSet<string> seenEmails)
    {
        if (candidate.ConsentStatus == "Revoked")
        {
            skipped.Add(new EmailCampaignSkippedRecipient(candidate.Name, candidate.Email, "E-Mail-Versand widerrufen"));
            return;
        }
        if (string.IsNullOrWhiteSpace(candidate.Email) || !MailAddress.TryCreate(candidate.Email, out var address) ||
            !string.Equals(address.Address, candidate.Email, StringComparison.OrdinalIgnoreCase))
        {
            skipped.Add(new EmailCampaignSkippedRecipient(candidate.Name, candidate.Email, "E-Mail-Adresse fehlt oder ist ungültig"));
            return;
        }
        if (!seenEmails.Add(candidate.Email))
        {
            skipped.Add(new EmailCampaignSkippedRecipient(candidate.Name, candidate.Email, "Doppelte E-Mail-Adresse"));
            return;
        }
        recipients.Add(new CampaignRecipient(candidate.Id, candidate.Name, candidate.Email, candidate.Source, candidate.ConsentStatus));
    }

    /// <summary>Ermittelt die Platzhalterwerte eines Empfängers für Betreff und Text.</summary>
    private async Task<Dictionary<string, string>> RecipientValuesAsync(
        Guid organizationId, string organizationName, CampaignRecipient recipient, CancellationToken cancellationToken)
    {
        var values = EmailPlaceholderRenderer.ExampleValues(organizationName);
        values["Vorname"] = ""; values["Nachname"] = ""; values["Name"] = recipient.Name;
        values["Firma"] = ""; values["Mitgliedsnummer"] = ""; values["E-Mail"] = recipient.Email;
        if (recipient.Source == "Mitglied")
        {
            var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == recipient.Id, cancellationToken);
            if (member is not null)
            {
                values["Vorname"] = member.FirstName ?? ""; values["Nachname"] = member.LastName ?? "";
                values["Firma"] = member.CompanyName ?? "";
                values["Mitgliedsnummer"] = member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "";
            }
        }
        else
        {
            var contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.ContactId == recipient.Id, cancellationToken);
            if (contact is not null)
            {
                values["Vorname"] = contact.FirstName ?? ""; values["Nachname"] = contact.LastName ?? "";
                values["Firma"] = contact.CompanyName ?? "";
            }
        }
        return values;
    }

    private static string DisplayMemberName(Member member) =>
        member.MemberType == "Company" ? member.CompanyName ?? "Mitglied"
            : string.Join(" ", new[] { member.FirstName, member.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } name
                ? name : member.PrimaryEmail ?? member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "Mitglied";

    private static string DisplayContactName(Contact contact) =>
        contact.ContactType == "Company" ? contact.CompanyName ?? "Kontakt"
            : string.Join(" ", new[] { contact.FirstName, contact.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } name
                ? name : contact.Email ?? "Kontakt";

    private static EmailRecipientFilter DeserializeFilter(string json) =>
        string.IsNullOrWhiteSpace(json) ? new EmailRecipientFilter() :
        JsonSerializer.Deserialize<EmailRecipientFilter>(json, JsonOptions) ?? new EmailRecipientFilter();

    private static string? Truncate(string? value, int length) =>
        value is null ? null : value.Length <= length ? value : value[..length];

    private static EmailCampaignResponse ToResponse(EmailCampaign item, string? templateName) =>
        new(item.EmailCampaignId, item.Name, item.EmailTemplateId, templateName, item.Subject, item.Body,
            DeserializeFilter(item.RecipientFilter), item.CreatedBy, item.ScheduledAt, item.Status, item.CreatedAt, item.UpdatedAt);

    private void Audit(Guid organizationId, Guid actorId, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "EmailCampaign", EntityId = entityId, Action = action,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = summary
        });

    private sealed record CampaignRecipient(Guid Id, string Name, string Email, string Source, string ConsentStatus);

    /// <summary>Hält einen noch zu prüfenden Empfängerkandidaten mit optionaler E-Mail-Adresse fest.</summary>
    private sealed record CampaignRecipientCandidate(Guid Id, string Name, string? Email, string Source, string ConsentStatus);
}

/// <summary>Verwaltet Automatisierungsregeln und erzeugt beziehungsweise verarbeitet fällige Versandaufträge.</summary>
public interface IAutomatedEmailService
{
    /// <summary>Listet Regeln der Organisation.</summary>
    Task<IReadOnlyList<AutomatedEmailRuleResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken);
    /// <summary>Legt eine Regel an.</summary>
    Task<AutomatedEmailRuleResponse> CreateAsync(Guid organizationId, Guid actorId, AutomatedEmailRuleRequest request, CancellationToken cancellationToken);
    /// <summary>Ändert eine Regel.</summary>
    Task<AutomatedEmailRuleResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid ruleId, AutomatedEmailRuleRequest request, CancellationToken cancellationToken);
    /// <summary>Legt fällige Aufträge an und verarbeitet sie idempotent für das lokale Datum.</summary>
    Task ProcessDueAsync(Guid organizationId, DateOnly localToday, CancellationToken cancellationToken);
}

/// <summary>Führt Regeln, Auftragserzeugung und Versand für Geburtstags- und Jubiläumsnachrichten aus.</summary>
public sealed class AutomatedEmailService(
    WeVereinDbContext db,
    ISmtpSettingsService smtpSettings,
    IEmailSender emailSender) : IAutomatedEmailService
{
    public static readonly string[] TriggerTypes = ["Birthday", "MembershipAnniversary"];

    /// <summary>Listet Regeln mit Vorlagennamen.</summary>
    public async Task<IReadOnlyList<AutomatedEmailRuleResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var rules = await db.AutomatedEmailRules.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.TriggerType).ToListAsync(cancellationToken);
        var templates = await db.EmailTemplates.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .ToDictionaryAsync(item => item.EmailTemplateId, item => item.Name, cancellationToken);
        return rules.Select(item => ToResponse(item, templates.GetValueOrDefault(item.TemplateId, "Unbekannte Vorlage"))).ToArray();
    }

    /// <summary>Validates und speichert eine neue Automatisierungsregel.</summary>
    public async Task<AutomatedEmailRuleResponse> CreateAsync(Guid organizationId, Guid actorId, AutomatedEmailRuleRequest request, CancellationToken cancellationToken)
    {
        var values = await ValidateRequestAsync(organizationId, request, null, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var rule = new AutomatedEmailRule
        {
            AutomatedEmailRuleId = Guid.NewGuid(), OrganizationId = organizationId, TriggerType = values.TriggerType,
            TemplateId = values.TemplateId, IsActive = values.IsActive, SendOffsetDays = values.SendOffsetDays,
            CreatedAt = now, UpdatedAt = now
        };
        db.AutomatedEmailRules.Add(rule);
        Audit(organizationId, actorId, rule.AutomatedEmailRuleId, "AutomatedEmailRuleCreated", $"Automatisierungsregel angelegt: {rule.TriggerType}");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(rule, values.TemplateName);
    }

    /// <summary>Ändert eine Regel und schützt die eindeutige aktive Regel je Auslöser.</summary>
    public async Task<AutomatedEmailRuleResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid ruleId, AutomatedEmailRuleRequest request, CancellationToken cancellationToken)
    {
        var rule = await db.AutomatedEmailRules.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.AutomatedEmailRuleId == ruleId, cancellationToken);
        if (rule is null) return null;
        var merged = new AutomatedEmailRuleRequest
        {
            TriggerType = request.TriggerType ?? rule.TriggerType, TemplateId = request.TemplateId ?? rule.TemplateId,
            IsActive = request.IsActive ?? rule.IsActive, SendOffsetDays = request.SendOffsetDays ?? rule.SendOffsetDays
        };
        var values = await ValidateRequestAsync(organizationId, merged, ruleId, cancellationToken);
        rule.TriggerType = values.TriggerType; rule.TemplateId = values.TemplateId;
        rule.IsActive = values.IsActive; rule.SendOffsetDays = values.SendOffsetDays; rule.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(organizationId, actorId, ruleId, "AutomatedEmailRuleUpdated", $"Automatisierungsregel geändert: {rule.TriggerType}");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(rule, values.TemplateName);
    }

    /// <summary>Validiert Trigger, Vorlage, Offset und aktive Eindeutigkeit.</summary>
    private async Task<(string TriggerType, Guid TemplateId, string TemplateName, bool IsActive, int SendOffsetDays)> ValidateRequestAsync(
        Guid organizationId, AutomatedEmailRuleRequest request, Guid? existingRuleId, CancellationToken cancellationToken)
    {
        var trigger = request.TriggerType ?? "";
        if (!TriggerTypes.Contains(trigger)) throw new ArgumentException("Der Auslösertyp wird nicht unterstützt.");
        if (request.TemplateId is null) throw new ArgumentException("Eine Vorlage ist erforderlich.");
        var template = await db.EmailTemplates.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.EmailTemplateId == request.TemplateId, cancellationToken)
            ?? throw new ArgumentException("Die gewählte Vorlage ist nicht verfügbar.");
        EmailPlaceholderRenderer.Validate(template.Subject, template.Body, allowAutomatedPlaceholders: true);
        var isActive = request.IsActive ?? false;
        if (isActive && !template.IsActive) throw new ArgumentException("Eine aktive Regel erfordert eine aktive Vorlage.");
        var offset = request.SendOffsetDays ?? 0;
        if (offset is < 0 or > 365) throw new ArgumentException("Der Vorlauf muss zwischen 0 und 365 Tagen liegen.");
        if (isActive && await db.AutomatedEmailRules.AnyAsync(item => item.OrganizationId == organizationId &&
                item.AutomatedEmailRuleId != existingRuleId && item.TriggerType == trigger && item.IsActive, cancellationToken))
            throw new ArgumentException("Für diesen Auslöser existiert bereits eine aktive Regel.");
        return (trigger, template.EmailTemplateId, template.Name, isActive, offset);
    }

    /// <summary>Legt fällige Versandaufträge an und versendet oder überspringt sie idempotent.</summary>
    public async Task ProcessDueAsync(Guid organizationId, DateOnly localToday, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        if (organization is null) return;
        var rules = await db.AutomatedEmailRules.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.IsActive).ToListAsync(cancellationToken);
        var templates = await db.EmailTemplates.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.IsActive)
            .ToDictionaryAsync(item => item.EmailTemplateId, cancellationToken);
        var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId && !item.IsDeleted && item.Status == "Active").ToListAsync(cancellationToken);
        var existingKeys = (await db.AutomatedEmailDispatches.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => new { item.MemberId, item.TriggerType, item.OccasionDate }).ToListAsync(cancellationToken))
            .Select(item => (item.MemberId, item.TriggerType, item.OccasionDate)).ToHashSet();
        var newDispatches = new List<AutomatedEmailDispatch>();
        foreach (var rule in rules)
        {
            if (!templates.ContainsKey(rule.TemplateId)) continue;
            foreach (var member in members)
            {
                if (!CanReceiveAutomated(member)) continue;
                foreach (var occasion in CandidateOccasions(rule, member, localToday))
                {
                    var scheduled = occasion.AddDays(-rule.SendOffsetDays);
                    if (scheduled > localToday || localToday > occasion) continue;
                    var key = (member.MemberId, rule.TriggerType, occasion);
                    if (!existingKeys.Add(key)) continue;
                    newDispatches.Add(new AutomatedEmailDispatch
                    {
                        AutomatedEmailDispatchId = Guid.NewGuid(), OrganizationId = organizationId,
                        AutomatedEmailRuleId = rule.AutomatedEmailRuleId, MemberId = member.MemberId,
                        TriggerType = rule.TriggerType, OccasionDate = occasion, ScheduledSendDate = scheduled,
                        Status = "Pending", CreatedAt = DateTimeOffset.UtcNow
                    });
                }
            }
        }
        db.AutomatedEmailDispatches.AddRange(newDispatches);
        await db.SaveChangesAsync(cancellationToken);
        var pending = await db.AutomatedEmailDispatches.Where(item => item.OrganizationId == organizationId && item.Status == "Pending").ToListAsync(cancellationToken);
        var memberMap = members.ToDictionary(item => item.MemberId);
        var ruleMap = rules.ToDictionary(item => item.AutomatedEmailRuleId);
        if (pending.Count == 0) return;
        var effective = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        foreach (var dispatch in pending.OrderBy(item => item.ScheduledSendDate).ThenBy(item => item.AutomatedEmailDispatchId))
        {
            if (dispatch.OccasionDate < localToday)
            {
                dispatch.Status = "Skipped"; dispatch.ProcessedAt = DateTimeOffset.UtcNow;
                dispatch.ErrorMessage = "Anlassdatum überschritten."; continue;
            }
            if (dispatch.ScheduledSendDate > localToday) continue;
            if (!ruleMap.TryGetValue(dispatch.AutomatedEmailRuleId, out var rule) || !rule.IsActive ||
                !templates.TryGetValue(rule.TemplateId, out var template) ||
                !memberMap.TryGetValue(dispatch.MemberId, out var member) || !CanReceiveAutomated(member))
            {
                dispatch.Status = "Skipped"; dispatch.ProcessedAt = DateTimeOffset.UtcNow;
                dispatch.ErrorMessage = "Versandvoraussetzungen nicht mehr erfüllt."; continue;
            }
            if (!effective.IsComplete())
            {
                dispatch.Status = "Failed"; dispatch.ProcessedAt = DateTimeOffset.UtcNow;
                dispatch.ErrorMessage = "Die SMTP-Konfiguration ist unvollständig.";
                db.EmailLogs.Add(Log(organizationId, dispatch, member, template, organization.Name, "Failed", dispatch.ErrorMessage));
                continue;
            }
            var values = MemberValues(member, organization.Name, dispatch, rule);
            var subject = EmailPlaceholderRenderer.Render(template.Subject, values);
            var body = EmailPlaceholderRenderer.Render(template.Body, values);
            try
            {
                await emailSender.SendAsync(organizationId, member.PrimaryEmail!, subject, body, cancellationToken);
                dispatch.Status = "Sent"; dispatch.ProcessedAt = DateTimeOffset.UtcNow; dispatch.ErrorMessage = null;
                db.EmailLogs.Add(Log(organizationId, dispatch, member, template, organization.Name, "Sent", null, subject, body));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                dispatch.Status = "Failed"; dispatch.ProcessedAt = DateTimeOffset.UtcNow;
                dispatch.ErrorMessage = Truncate(exception.Message, 1000);
                db.EmailLogs.Add(Log(organizationId, dispatch, member, template, organization.Name, "Failed", dispatch.ErrorMessage, subject, body));
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Prüft die Voraussetzungen für automatisierte Nachrichten an ein Mitglied.</summary>
    private static bool CanReceiveAutomated(Member member) =>
        member.Status == "Active" && !member.IsDeleted && member.EmailConsentStatus == "Granted" &&
        member.AutomatedEmailsEnabled && !string.IsNullOrWhiteSpace(member.PrimaryEmail) &&
        MailAddress.TryCreate(member.PrimaryEmail, out var address) && string.Equals(address.Address, member.PrimaryEmail, StringComparison.OrdinalIgnoreCase);

    /// <summary>Ermittelt mögliche Anlassdaten im aktuellen und angrenzenden Kalenderjahren.</summary>
    private static IEnumerable<DateOnly> CandidateOccasions(AutomatedEmailRule rule, Member member, DateOnly localToday)
    {
        for (var year = localToday.Year - 1; year <= localToday.Year + 1; year++)
        {
            if (rule.TriggerType == "Birthday")
            {
                if (member.BirthDate is not { } birth) continue;
                yield return SafeDate(year, birth.Month, birth.Day);
            }
            else if (rule.TriggerType == "MembershipAnniversary")
            {
                if (member.EntryDate is not { } entry || year <= entry.Year) continue;
                yield return SafeDate(year, entry.Month, entry.Day);
            }
        }
    }

    /// <summary>Erzeugt ein gültiges Datum und begrenzt den 29. Februar auf den 28. Februar in Nicht-Schaltjahren.</summary>
    private static DateOnly SafeDate(int year, int month, int day) =>
        new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

    /// <summary>Ermittelt Platzhalterwerte für einen automatisierten Versand.</summary>
    private static Dictionary<string, string> MemberValues(Member member, string organizationName, AutomatedEmailDispatch dispatch, AutomatedEmailRule rule)
    {
        var values = EmailPlaceholderRenderer.ExampleValues(organizationName, automated: true);
        values["Vorname"] = member.FirstName ?? ""; values["Nachname"] = member.LastName ?? "";
        values["Name"] = member.MemberType == "Company" ? member.CompanyName ?? "Mitglied"
            : string.Join(" ", new[] { member.FirstName, member.LastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
        values["Firma"] = member.CompanyName ?? ""; values["Mitgliedsnummer"] = member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "";
        values["E-Mail"] = member.PrimaryEmail ?? ""; values["Anlass"] = rule.TriggerType == "Birthday" ? "Geburtstag" : "Jubiläum";
        values["Anlassdatum"] = dispatch.OccasionDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        values["Jubiläumsjahre"] = rule.TriggerType == "MembershipAnniversary" && member.EntryDate is { } entry
            ? (dispatch.OccasionDate.Year - entry.Year).ToString(CultureInfo.InvariantCulture) : "";
        return values;
    }

    /// <summary>Erzeugt einen EmailLog-Eintrag für einen automatisierten Versandversuch.</summary>
    private static EmailLog Log(Guid organizationId, AutomatedEmailDispatch dispatch, Member member, EmailTemplate template,
        string organizationName, string status, string? error, string? subject = null, string? body = null)
    {
        var values = MemberValues(member, organizationName, dispatch, new AutomatedEmailRule
        {
            AutomatedEmailRuleId = dispatch.AutomatedEmailRuleId, OrganizationId = organizationId,
            TriggerType = dispatch.TriggerType, TemplateId = template.EmailTemplateId
        });
        return new EmailLog
        {
            EmailLogId = Guid.NewGuid(), OrganizationId = organizationId, Module = "communications",
            Recipient = member.PrimaryEmail ?? "", Subject = subject ?? EmailPlaceholderRenderer.Render(template.Subject, values),
            SentAt = DateTimeOffset.UtcNow, Status = status, RelatedEntityType = "AutomatedEmailRule",
            RelatedEntityId = dispatch.AutomatedEmailRuleId, Body = body ?? EmailPlaceholderRenderer.Render(template.Body, values),
            ErrorMessage = error
        };
    }

    private static string? Truncate(string? value, int length) =>
        value is null ? null : value.Length <= length ? value : value[..length];

    private static AutomatedEmailRuleResponse ToResponse(AutomatedEmailRule item, string templateName) =>
        new(item.AutomatedEmailRuleId, item.TriggerType, item.TemplateId, templateName, item.IsActive,
            item.SendOffsetDays, item.CreatedAt, item.UpdatedAt);

    private void Audit(Guid organizationId, Guid actorId, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "AutomatedEmailRule", EntityId = entityId, Action = action,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = summary
        });
}

/// <summary>Verarbeitet geplante Kampagnen und fällige automatisierte Versandaufträge im Hintergrund.</summary>
public sealed class EmailDispatchBackgroundService(IServiceScopeFactory scopeFactory, ILogger<EmailDispatchBackgroundService> logger) : BackgroundService
{
    /// <summary>Prüft regelmäßig alle Organisationen und verarbeitet fällige Versandaufträge.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
                var campaigns = scope.ServiceProvider.GetRequiredService<IEmailCampaignService>();
                var automated = scope.ServiceProvider.GetRequiredService<IAutomatedEmailService>();
                var organizations = await db.Organizations.AsNoTracking()
                    .Select(item => new { item.OrganizationId, item.TimeZone }).ToListAsync(stoppingToken);
                var now = DateTimeOffset.UtcNow;
                foreach (var organization in organizations)
                {
                    try
                    {
                        var localDate = LocalDate(now, organization.TimeZone);
                        await campaigns.ProcessDueAsync(organization.OrganizationId, now, stoppingToken);
                        await automated.ProcessDueAsync(organization.OrganizationId, localDate, stoppingToken);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        logger.LogWarning(exception, "E-Mail-Versand für Organisation {OrganizationId} fehlgeschlagen.", organization.OrganizationId);
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Periodische E-Mail-Verarbeitung fehlgeschlagen.");
            }
            try { await timer.WaitForNextTickAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Ermittelt das lokale Datum anhand der gespeicherten Organisationszeitzone.</summary>
    internal static DateOnly LocalDate(DateTimeOffset utcNow, string? timeZone)
    {
        try
        {
            var zone = string.IsNullOrWhiteSpace(timeZone) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(timeZone);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
        }
        catch (TimeZoneNotFoundException) { return DateOnly.FromDateTime(utcNow.UtcDateTime); }
        catch (InvalidTimeZoneException) { return DateOnly.FromDateTime(utcNow.UtcDateTime); }
    }
}
