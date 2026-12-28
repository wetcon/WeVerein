namespace WeVerein.Api.Domain;

/// <summary>Speichert die organisationsgebundenen SMTP-Zugangsdaten; das Passwort wird ausschließlich verschlüsselt abgelegt.</summary>
public sealed class OrganizationSmtpSettings
{
    public Guid OrganizationId { get; set; }
    public required string Host { get; set; }
    public int Port { get; set; } = 587;
    public required string From { get; set; }
    public required string PublicBaseUrl { get; set; }
    public string? Username { get; set; }
    public string? EncryptedPassword { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedBy { get; set; }
}

/// <summary>Beschreibt eine wiederverwendbare E-Mail-Vorlage mit Betreff und Klartexttext.</summary>
public sealed class EmailTemplate
{
    public Guid EmailTemplateId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string Subject { get; set; }
    public required string Body { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Ordnet einer Systembenachrichtigung optional eine wiederverwendbare E-Mail-Vorlage zu.</summary>
public sealed class NotificationEmailTemplate
{
    public Guid NotificationEmailTemplateId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string NotificationType { get; set; }
    public Guid EmailTemplateId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Beschreibt eine Serien-E-Mail mit gespeichertem Empfängerfilter und Versandstatus.</summary>
public sealed class EmailCampaign
{
    public Guid EmailCampaignId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public Guid? EmailTemplateId { get; set; }
    public required string Subject { get; set; }
    public required string Body { get; set; }
    public string RecipientFilter { get; set; } = "{}";
    public Guid CreatedBy { get; set; }
    public DateTimeOffset? ScheduledAt { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Konfiguriert eine automatische Nachricht zu einem Mitgliedsanlass.</summary>
public sealed class AutomatedEmailRule
{
    public Guid AutomatedEmailRuleId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string TriggerType { get; set; }
    public Guid TemplateId { get; set; }
    public bool IsActive { get; set; }
    public int SendOffsetDays { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Bewahrt einen einmaligen Versandauftrag je Mitglied, Auslöser und Anlassdatum auf.</summary>
public sealed class AutomatedEmailDispatch
{
    public Guid AutomatedEmailDispatchId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid AutomatedEmailRuleId { get; set; }
    public Guid MemberId { get; set; }
    public required string TriggerType { get; set; }
    public DateOnly OccasionDate { get; set; }
    public DateOnly ScheduledSendDate { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? ErrorMessage { get; set; }
}
