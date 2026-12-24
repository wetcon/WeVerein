namespace WeVerein.Api.Domain;

/// <summary>Protokolliert einen Sicherungslauf mit Zeitpunkt, Ergebnis, Ablageort und Prüfsumme.</summary>
public sealed class BackupRun
{
    public Guid BackupRunId { get; set; }
    public required string DatabaseReference { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public required string Status { get; set; }
    public string? StorageReference { get; set; }
    public string? Checksum { get; set; }
    public long? SizeBytes { get; set; }
    public DateTimeOffset? RetainUntil { get; set; }
    public string? FailureReason { get; set; }
    public long? FreeSpaceBytes { get; set; }
    public bool LowDiskSpaceWarning { get; set; }
}

/// <summary>Erfasst betriebliche Änderungen der Datensicherung ohne Organisationsbezug.</summary>
public sealed class OperationAuditEntry
{
    public Guid OperationAuditEntryId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public required string Actor { get; set; }
    public required string DatabaseReference { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public required string Summary { get; set; }
}
