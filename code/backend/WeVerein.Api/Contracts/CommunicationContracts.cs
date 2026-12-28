namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt die organisationsgebundenen SMTP-Einstellungen ohne Rückgabe des Passworts.</summary>
public sealed record SmtpSettingsResponse(
    string Host,
    int Port,
    string From,
    string PublicBaseUrl,
    string? Username,
    bool HasPassword,
    bool IsConfigured,
    bool UsesFallback);

/// <summary>Enthält die zu speichernden SMTP-Einstellungen samt optionalem neuem oder zu entfernendem Passwort.</summary>
public sealed class SmtpSettingsUpdateRequest
{
    public string? Host { get; init; }
    public int? Port { get; init; }
    public string? From { get; init; }
    public string? PublicBaseUrl { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
    public bool ClearPassword { get; init; }
}

/// <summary>Beschreibt eine E-Mail-Vorlage.</summary>
public sealed record EmailTemplateResponse(
    Guid EmailTemplateId,
    string Name,
    string Subject,
    string Body,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Enthält die Felder zum Anlegen oder Ändern einer E-Mail-Vorlage.</summary>
public sealed class EmailTemplateRequest
{
    public string? Name { get; init; }
    public string? Subject { get; init; }
    public string? Body { get; init; }
    public bool? IsActive { get; init; }
}

/// <summary>Enthält Betreff und Text für eine Vorlagenvorschau.</summary>
public sealed class EmailTemplatePreviewRequest
{
    public string? Subject { get; init; }
    public string? Body { get; init; }
}

/// <summary>Zeigt die mit Beispieldaten gerenderte Vorlagenvorschau.</summary>
public sealed record EmailTemplatePreviewResponse(string Subject, string Body);

/// <summary>Beschreibt eine Benachrichtigungsart samt Platzhaltern und aktueller Vorlagenzuordnung.</summary>
public sealed record NotificationEmailTemplateResponse(
    string NotificationType,
    string DisplayName,
    string Module,
    IReadOnlyList<string> AllowedPlaceholders,
    IReadOnlyList<string> RequiredPlaceholders,
    Guid? EmailTemplateId,
    string? EmailTemplateName);

/// <summary>Enthält die Vorlagenkennung zum Zuordnen oder Entfernen einer Benachrichtigungsvorlage.</summary>
public sealed class NotificationEmailTemplateRequest
{
    public Guid? EmailTemplateId { get; init; }
}

/// <summary>Zeigt Betreff und Text einer Benachrichtigungsart mit festen Beispieldaten.</summary>
public sealed record NotificationEmailPreviewResponse(string Subject, string Body, bool UsesTemplate);

/// <summary>Beschreibt die gespeicherten Empfängerfilter einer Kampagne.</summary>
public sealed class EmailRecipientFilter
{
    public IReadOnlyList<Guid>? MemberIds { get; init; }
    public IReadOnlyList<Guid>? ContactIds { get; init; }
    public string? MemberStatus { get; init; }
    public string? MemberType { get; init; }
    public Guid? GroupId { get; init; }
    public string? ContactType { get; init; }
    public string? Search { get; init; }
}

/// <summary>Beschreibt eine Kampagne für Serien-E-Mails.</summary>
public sealed record EmailCampaignResponse(
    Guid EmailCampaignId,
    string Name,
    Guid? EmailTemplateId,
    string? EmailTemplateName,
    string Subject,
    string Body,
    EmailRecipientFilter RecipientFilter,
    Guid CreatedBy,
    DateTimeOffset? ScheduledAt,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Enthält die Felder zum Anlegen oder Ändern einer Kampagne.</summary>
public sealed class EmailCampaignRequest
{
    public string? Name { get; init; }
    public Guid? EmailTemplateId { get; init; }
    public string? Subject { get; init; }
    public string? Body { get; init; }
    public EmailRecipientFilter? RecipientFilter { get; init; }
    public DateTimeOffset? ScheduledAt { get; init; }
}

/// <summary>Bestätigt einen Versandauftrag für eine Kampagne.</summary>
public sealed record EmailCampaignSendRequest(bool Confirmed);

/// <summary>Beschreibt einen adressierbaren Empfänger in der Versandvorschau.</summary>
public sealed record EmailCampaignRecipientPreview(Guid Id, string Name, string Email, string Source);

/// <summary>Beschreibt einen übersprungenen Empfänger samt Grund.</summary>
public sealed record EmailCampaignSkippedRecipient(string Name, string? Email, string Reason);

/// <summary>Enthält Empfängerzahl, übersprungene Empfänger und gerenderte Vorschauwerte.</summary>
public sealed record EmailCampaignPreviewResponse(
    int RecipientCount,
    int SkippedCount,
    IReadOnlyList<EmailCampaignRecipientPreview> Recipients,
    IReadOnlyList<EmailCampaignSkippedRecipient> Skipped,
    string Subject,
    string Body);

/// <summary>Beschreibt eine Regel für automatisierte Anlassnachrichten.</summary>
public sealed record AutomatedEmailRuleResponse(
    Guid AutomatedEmailRuleId,
    string TriggerType,
    Guid TemplateId,
    string TemplateName,
    bool IsActive,
    int SendOffsetDays,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Enthält die Felder zum Anlegen oder Ändern einer Automatisierungsregel.</summary>
public sealed class AutomatedEmailRuleRequest
{
    public string? TriggerType { get; init; }
    public Guid? TemplateId { get; init; }
    public bool? IsActive { get; init; }
    public int? SendOffsetDays { get; init; }
}
