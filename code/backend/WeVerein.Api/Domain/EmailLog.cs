namespace WeVerein.Api.Domain;

public sealed class EmailLog
{
    public Guid EmailLogId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Recipient { get; set; }
    public required string Subject { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public required string Status { get; set; }
    public required string Module { get; set; }
    public string? RelatedEntityType { get; set; }
    public Guid? RelatedEntityId { get; set; }
    public string? Body { get; set; }

    /// <summary>Enthält bei fehlgeschlagenem Versand eine technische Fehlerbeschreibung ohne Zugangsdaten.</summary>
    public string? ErrorMessage { get; set; }
}
