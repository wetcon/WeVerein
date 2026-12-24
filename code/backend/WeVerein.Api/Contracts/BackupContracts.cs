namespace WeVerein.Api.Contracts;

/// <summary>Zeigt einen Sicherungslauf mit Ergebnis, Artefakt und Prüfsumme.</summary>
public sealed record BackupRunResponse(
    Guid BackupRunId,
    string DatabaseReference,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string Status,
    string? StorageReference,
    string? Checksum,
    long? SizeBytes,
    DateTimeOffset? RetainUntil,
    string? FailureReason,
    long? FreeSpaceBytes,
    bool LowDiskSpaceWarning);
