namespace WeVerein.Api.Domain;

/// <summary>Ordnet Vereinsdateien und weitere Ordner in einem benannten Ordner innerhalb einer Organisation.</summary>
public sealed class FileFolder
{
    public Guid FileFolderId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? ParentFolderId { get; set; }
    public required string Name { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ModifiedAt { get; set; }
}

/// <summary>Speichert eine Vereinsdatei samt Inhalt, optionalem Ablaufdatum und optionalem öffentlichem Link.</summary>
public sealed class FileEntry
{
    public Guid FileEntryId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? FolderId { get; set; }
    public required string Name { get; set; }
    public required string StorageKey { get; set; }
    public required string MimeType { get; set; }
    public long SizeBytes { get; set; }
    /// <summary>Alter Dateiinhalt in der Datenbank; bleibt nur für vor der Dateiablage gespeicherte Dateien gefüllt.</summary>
    public byte[]? Content { get; set; }

    /// <summary>SHA-256-Prüfsumme des Inhalts in der Dateiablage; leer bei älteren Dateien mit Inhalt in der Datenbank.</summary>
    public string? ContentSha256 { get; set; }

    public Guid UploadedBy { get; set; }

    /// <summary>Letzter Tag, an dem Mitglieder und öffentlicher Link die Datei abrufen können.</summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>Nicht erratbare Kennung des aktiven öffentlichen Links; leer ohne öffentlichen Link.</summary>
    public string? PublicToken { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ModifiedAt { get; set; }
}

/// <summary>Gewährt den Mitgliedern einer Gruppe Lesezugriff auf genau eine Datei oder einen Ordner samt Inhalt.</summary>
public sealed class FileShare
{
    public Guid FileShareId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? FileEntryId { get; set; }
    public Guid? FileFolderId { get; set; }
    public Guid GroupId { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
