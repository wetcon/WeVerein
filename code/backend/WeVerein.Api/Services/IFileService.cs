using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Dateien, Ordner, Gruppenfreigaben und öffentliche Links je Organisation.</summary>
/// <remarks>
/// Nicht vorhandene Einträge lösen <see cref="KeyNotFoundException"/> aus, ungültige Eingaben
/// <see cref="ArgumentException"/> und Namenskonflikte <see cref="InvalidOperationException"/>.
/// </remarks>
public interface IFileService
{
    /// <summary>Die maximale Größe eines einzelnen Dateiuploads in Bytes.</summary>
    long MaxFileSizeBytes { get; }

    /// <summary>Liefert den Inhalt eines Ordners oder Such- und Ablauftreffer über alle Ebenen.</summary>
    Task<FileListResponse> GetFilesAsync(
        Guid organizationId, Guid? folderId, string? search, bool expired, CancellationToken cancellationToken);

    /// <summary>Liefert alle Ordner der Organisation für Zielauswahl und Löschbestätigung.</summary>
    Task<IReadOnlyList<FileFolderNodeResponse>> GetFoldersAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Legt einen Ordner im angegebenen übergeordneten Ordner an.</summary>
    Task<FileFolderResponse> CreateFolderAsync(
        Guid organizationId, Guid actorId, FileFolderRequest request, CancellationToken cancellationToken);

    /// <summary>Benennt einen Ordner um oder verschiebt ihn mit seinem Inhalt.</summary>
    Task<FileFolderResponse> UpdateFolderAsync(
        Guid organizationId, Guid actorId, Guid folderId, UpdateFolderRequest request, CancellationToken cancellationToken);

    /// <summary>Speichert eine Datei nach Namens- und Konfliktprüfung; der Inhalt wird direkt in die Dateiablage geschrieben.</summary>
    Task<FileEntryResponse> UploadFileAsync(
        Guid organizationId, Guid actorId, FileUploadRequest request, Stream content, CancellationToken cancellationToken);

    /// <summary>Ändert Name, Ordner oder Ablaufdatum einer Datei.</summary>
    Task<FileEntryResponse> UpdateFileAsync(
        Guid organizationId, Guid actorId, Guid fileEntryId, UpdateFileRequest request, CancellationToken cancellationToken);

    /// <summary>Verschiebt ausgewählte Dateien und Ordner vollständig oder gar nicht.</summary>
    Task MoveAsync(Guid organizationId, Guid actorId, FileMoveRequest request, CancellationToken cancellationToken);

    /// <summary>Löscht ausgewählte Dateien und Ordner samt Inhalt nach Bestätigung vollständig oder gar nicht.</summary>
    Task DeleteAsync(Guid organizationId, Guid actorId, FileSelectionRequest request, CancellationToken cancellationToken);

    /// <summary>Setzt oder entfernt das Ablaufdatum ausgewählter Dateien vollständig oder gar nicht.</summary>
    Task SetExpiryAsync(Guid organizationId, Guid actorId, FileExpiryRequest request, CancellationToken cancellationToken);

    /// <summary>Liefert eine Datei der Organisation unabhängig von Freigaben und Ablaufdatum.</summary>
    Task<FileDownloadContent?> GetDownloadAsync(Guid organizationId, Guid fileEntryId, CancellationToken cancellationToken);

    /// <summary>Liefert eine Datei über ihren aktiven, nicht abgelaufenen öffentlichen Link.</summary>
    Task<FileDownloadContent?> GetPublicDownloadAsync(string token, CancellationToken cancellationToken);

    /// <summary>Erzeugt nach Bestätigung ein Archiv der ausgewählten Dateien und Ordnerinhalte.</summary>
    Task<FileBatchDownload> CreateBatchDownloadAsync(
        Guid organizationId, FileSelectionRequest request, CancellationToken cancellationToken);

    /// <summary>Liefert eigene und geerbte Freigaben einer Datei.</summary>
    Task<FileSharesResponse> GetFileSharesAsync(Guid organizationId, Guid fileEntryId, CancellationToken cancellationToken);

    /// <summary>Liefert eigene und geerbte Freigaben eines Ordners.</summary>
    Task<FileSharesResponse> GetFolderSharesAsync(Guid organizationId, Guid folderId, CancellationToken cancellationToken);

    /// <summary>Ersetzt die eigenen Freigaben einer Datei durch die übergebenen Gruppen.</summary>
    Task<FileSharesResponse> SetFileSharesAsync(
        Guid organizationId, Guid actorId, Guid fileEntryId, FileSharesRequest request, CancellationToken cancellationToken);

    /// <summary>Ersetzt die eigenen Freigaben eines Ordners durch die übergebenen Gruppen.</summary>
    Task<FileSharesResponse> SetFolderSharesAsync(
        Guid organizationId, Guid actorId, Guid folderId, FileSharesRequest request, CancellationToken cancellationToken);

    /// <summary>Erstellt nach Bestätigung einen öffentlichen Link oder liefert den bereits aktiven.</summary>
    Task<FileEntryResponse> CreatePublicLinkAsync(
        Guid organizationId, Guid actorId, Guid fileEntryId, bool confirmed, CancellationToken cancellationToken);

    /// <summary>Deaktiviert den öffentlichen Link einer Datei endgültig.</summary>
    Task RevokePublicLinkAsync(Guid organizationId, Guid actorId, Guid fileEntryId, CancellationToken cancellationToken);
}
