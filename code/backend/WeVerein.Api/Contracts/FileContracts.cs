using Microsoft.AspNetCore.Http;

namespace WeVerein.Api.Contracts;

/// <summary>Legt Name und übergeordneten Ordner eines neuen Dateiordners fest.</summary>
public sealed class FileFolderRequest
{
    public string? Name { get; init; }
    public Guid? ParentFolderId { get; init; }
}

/// <summary>Benennt einen Ordner um oder verschiebt ihn; nicht angegebene Werte bleiben unverändert.</summary>
public sealed class UpdateFolderRequest
{
    public string? Name { get; init; }
    public Guid? ParentFolderId { get; init; }
    public bool ClearParentFolder { get; init; }
}

/// <summary>Nimmt eine hochzuladende Datei mit Zielordner, Ablaufdatum und Verhalten bei Namenskonflikten entgegen.</summary>
public sealed class FileUploadRequest
{
    public IFormFile? File { get; set; }
    public string? Name { get; set; }
    public Guid? FolderId { get; set; }
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>„replace“ ersetzt eine gleichnamige Datei, „keepBoth“ vergibt eine fortlaufende Nummer.</summary>
    public string? Conflict { get; set; }
}

/// <summary>Ändert Name, Ordner oder Ablaufdatum einer Datei; nicht angegebene Werte bleiben unverändert.</summary>
public sealed class UpdateFileRequest
{
    public string? Name { get; init; }
    public Guid? FolderId { get; init; }
    public bool ClearFolder { get; init; }
    public DateOnly? ExpiresOn { get; init; }
    public bool ClearExpiresOn { get; init; }
}

/// <summary>Beschreibt eine Gruppe mit Zugriff und kennzeichnet die Gruppe aller Mitglieder.</summary>
public sealed record FileGroupResponse(Guid GroupId, string Name, bool IsMainGroup, bool IsActive);

/// <summary>Verweist mit Kennung und Name auf einen Ordner im Pfad.</summary>
public sealed record FileFolderReference(Guid FileFolderId, string Name);

/// <summary>Beschreibt einen Ordner in der Ordneransicht samt wirksamen und eigenen Gruppenfreigaben.</summary>
public sealed record FileFolderResponse(
    Guid FileFolderId,
    string Name,
    Guid? ParentFolderId,
    string Location,
    int ItemCount,
    DateTimeOffset ModifiedAt,
    IReadOnlyList<FileGroupResponse> Groups,
    IReadOnlyList<Guid> OwnGroupIds);

/// <summary>Beschreibt einen Ordner für Zielauswahl und Löschbestätigung im Ordnerbaum.</summary>
public sealed record FileFolderNodeResponse(
    Guid FileFolderId,
    string Name,
    Guid? ParentFolderId,
    int FileCount,
    IReadOnlyList<FileGroupResponse> Groups);

/// <summary>Beschreibt eine Datei in der Ordneransicht samt Ablauf, Freigaben und öffentlichem Link.</summary>
public sealed record FileEntryResponse(
    Guid FileEntryId,
    string Name,
    Guid? FolderId,
    string Location,
    string MimeType,
    long SizeBytes,
    Guid UploadedBy,
    string UploaderName,
    DateTimeOffset CreatedAt,
    DateTimeOffset ModifiedAt,
    DateOnly? ExpiresOn,
    bool IsExpired,
    string? PublicUrl,
    IReadOnlyList<FileGroupResponse> Groups,
    IReadOnlyList<Guid> OwnGroupIds);

/// <summary>Enthält Pfad, Unterordner und Dateien eines Ordners oder die Treffer über alle Ebenen.</summary>
public sealed record FileListResponse(
    IReadOnlyList<FileFolderReference> Path,
    IReadOnlyList<FileGroupResponse> Groups,
    IReadOnlyList<FileFolderResponse> Folders,
    IReadOnlyList<FileEntryResponse> Files,
    string TimeZone);

/// <summary>Enthält den abrufbaren Inhalt einer Datei für den Download.</summary>
public sealed record FileDownloadContent(Guid FileEntryId, string Name, string MimeType, byte[] Content);

/// <summary>Setzt die eigenen Gruppenfreigaben einer Datei oder eines Ordners als vollständige Liste.</summary>
public sealed class FileSharesRequest
{
    public IReadOnlyList<Guid>? GroupIds { get; init; }
}

/// <summary>Beschreibt eine geerbte Freigabe mit ihrem Herkunftsordner.</summary>
public sealed record InheritedFileShareResponse(FileGroupResponse Group, Guid FileFolderId, string FolderName);

/// <summary>Enthält eigene, geerbte und auswählbare Gruppen einer Datei oder eines Ordners.</summary>
public sealed record FileSharesResponse(
    IReadOnlyList<FileGroupResponse> Own,
    IReadOnlyList<InheritedFileShareResponse> Inherited,
    IReadOnlyList<FileGroupResponse> Available);

/// <summary>Bestätigt, dass eine Datei ohne Anmeldung abrufbar werden soll.</summary>
public sealed class PublicLinkRequest
{
    public bool Confirmed { get; init; }
}

/// <summary>Bezeichnet ausgewählte Dateien und Ordner für eine bestätigte Sammelaktion.</summary>
public class FileSelectionRequest
{
    public IReadOnlyList<Guid>? FileEntryIds { get; init; }
    public IReadOnlyList<Guid>? FileFolderIds { get; init; }
    public bool Confirmed { get; init; }
}

/// <summary>Verschiebt ausgewählte Einträge in einen Ordner oder ohne Zielangabe auf die oberste Ebene.</summary>
public sealed class FileMoveRequest : FileSelectionRequest
{
    public Guid? TargetFolderId { get; init; }
}

/// <summary>Setzt für ausgewählte Dateien ein gemeinsames Ablaufdatum oder entfernt es ohne Datumsangabe.</summary>
public sealed class FileExpiryRequest
{
    public IReadOnlyList<Guid>? FileEntryIds { get; init; }
    public DateOnly? ExpiresOn { get; init; }
}

/// <summary>Enthält das erzeugte Dateiarchiv als einmalig lesbaren Datenstrom.</summary>
public sealed record FileBatchDownload(string FileName, string MimeType, Stream Content);

/// <summary>Beschreibt eine für das Mitglied zugängliche Datei ohne Verwaltungsangaben.</summary>
public sealed record MemberFileResponse(
    Guid FileEntryId,
    string Name,
    string MimeType,
    long SizeBytes,
    DateTimeOffset ModifiedAt,
    DateOnly? ExpiresOn);

/// <summary>Enthält die für das Mitglied zugänglichen Ordner und Dateien einer Ebene oder Suche.</summary>
public sealed record MemberFileListResponse(
    IReadOnlyList<FileFolderReference> Folders,
    IReadOnlyList<MemberFileResponse> Files);
