using System.IO.Compression;
using System.Linq.Expressions;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using FileShare = WeVerein.Api.Domain.FileShare;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Dateien, Ordner, Gruppenfreigaben und öffentliche Links je Organisation.</summary>
public sealed class FileService(
    WeVereinDbContext db,
    IFileContentStore contents,
    long maxFileSizeBytes = FileService.DefaultMaximumFileSizeBytes) : IFileService
{
    /// <summary>Standardmäßige maximale Größe eines einzelnen Dateiuploads in Bytes.</summary>
    public const long DefaultMaximumFileSizeBytes = 25L * 1024 * 1024;

    private const int MaximumFileNameLength = 300;
    private const int MaximumFolderNameLength = 200;
    private const string FileMissing = "Die Datei ist nicht vorhanden.";
    private const string FolderMissing = "Der Ordner ist nicht vorhanden.";

    /// <summary>Liest alle Dateiangaben außer dem Inhalt, damit Listen und Änderungen keine großen Daten laden.</summary>
    private static readonly Expression<Func<FileEntry, FileEntry>> WithoutContent = file => new FileEntry
    {
        FileEntryId = file.FileEntryId, OrganizationId = file.OrganizationId, FolderId = file.FolderId,
        Name = file.Name, StorageKey = file.StorageKey, MimeType = file.MimeType, SizeBytes = file.SizeBytes,
        UploadedBy = file.UploadedBy, ExpiresOn = file.ExpiresOn, PublicToken = file.PublicToken,
        ContentSha256 = file.ContentSha256, CreatedAt = file.CreatedAt, ModifiedAt = file.ModifiedAt
    };

    /// <inheritdoc />
    public long MaxFileSizeBytes { get; } = maxFileSizeBytes;

    /// <inheritdoc />
    public async Task<FileListResponse> GetFilesAsync(
        Guid organizationId, Guid? folderId, string? search, bool expired, CancellationToken cancellationToken)
    {
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        if (folderId is { } id && tree.Find(id) is null) throw new KeyNotFoundException(FolderMissing);
        var term = search?.Trim() ?? "";
        var allLevels = expired || term.Length > 0;
        var query = db.FileEntries.AsNoTracking().Where(file => file.OrganizationId == organizationId);
        if (!allLevels) query = query.Where(file => file.FolderId == folderId);
        if (expired) query = query.Where(file => file.ExpiresOn != null && file.ExpiresOn < tree.Today);
        var files = await query.Select(WithoutContent).ToListAsync(cancellationToken);
        var folders = expired ? [] : allLevels ? tree.Folders : tree.Children(folderId);
        // SQLite vergleicht Umlaute nicht unabhängig von der Großschreibung, deshalb filtert die Anwendung.
        if (term.Length > 0)
        {
            files = files.Where(file => file.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            folders = folders.Where(folder => folder.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        return new FileListResponse(
            tree.Chain(folderId).Reverse().Select(folder => new FileFolderReference(folder.FileFolderId, folder.Name)).ToArray(),
            tree.Describe(tree.FolderGroups(folderId)),
            await DescribeFoldersAsync(tree, organizationId, folders.ToArray(), cancellationToken),
            await DescribeFilesAsync(tree, organizationId, files, cancellationToken),
            tree.TimeZone);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FileFolderNodeResponse>> GetFoldersAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var counts = await FileCountsAsync(organizationId, cancellationToken);
        return tree.Folders.OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(folder => new FileFolderNodeResponse(folder.FileFolderId, folder.Name, folder.ParentFolderId,
                counts.GetValueOrDefault(folder.FileFolderId), tree.Describe(tree.FolderGroups(folder.FileFolderId))))
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<FileFolderResponse> CreateFolderAsync(
        Guid organizationId, Guid actorId, FileFolderRequest request, CancellationToken cancellationToken)
    {
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var name = NormalizeName(request.Name, MaximumFolderNameLength, "Der Ordnername");
        EnsureTarget(tree, request.ParentFolderId);
        EnsureFolderNameFree(tree, request.ParentFolderId, name, []);
        var now = DateTimeOffset.UtcNow;
        var folder = new FileFolder
        {
            FileFolderId = Guid.NewGuid(), OrganizationId = organizationId, ParentFolderId = request.ParentFolderId,
            Name = name, CreatedBy = actorId, CreatedAt = now, ModifiedAt = now
        };
        db.FileFolders.Add(folder);
        AddAudit(organizationId, actorId, "FileFolder", folder.FileFolderId, "FolderCreated", "Ordner angelegt.");
        await SaveAsync(cancellationToken);
        return await FolderResponseAsync(organizationId, folder.FileFolderId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FileFolderResponse> UpdateFolderAsync(
        Guid organizationId, Guid actorId, Guid folderId, UpdateFolderRequest request, CancellationToken cancellationToken)
    {
        if (request.ParentFolderId is not null && request.ClearParentFolder)
            throw new ArgumentException("Zielordner und oberste Ebene können nicht gleichzeitig angegeben werden.");
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var folder = await db.FileFolders.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.FileFolderId == folderId, cancellationToken)
            ?? throw new KeyNotFoundException(FolderMissing);
        var name = request.Name is null ? folder.Name : NormalizeName(request.Name, MaximumFolderNameLength, "Der Ordnername");
        var parentId = request.ClearParentFolder ? null : request.ParentFolderId ?? folder.ParentFolderId;
        if (parentId != folder.ParentFolderId)
        {
            EnsureTarget(tree, parentId);
            EnsureOutside(tree, folder, parentId);
        }
        EnsureFolderNameFree(tree, parentId, name, [folderId]);
        if (folder.Name != name)
        {
            folder.Name = name;
            folder.ModifiedAt = DateTimeOffset.UtcNow;
            AddAudit(organizationId, actorId, "FileFolder", folderId, "FolderUpdated", "Ordner umbenannt.");
        }
        if (folder.ParentFolderId != parentId)
        {
            folder.ParentFolderId = parentId;
            AddAudit(organizationId, actorId, "FileFolder", folderId, "FolderMoved", "Ordner verschoben.");
        }
        await SaveAsync(cancellationToken);
        return await FolderResponseAsync(organizationId, folderId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FileEntryResponse> UploadFileAsync(
        Guid organizationId, Guid actorId, FileUploadRequest request, Stream content, CancellationToken cancellationToken)
    {
        var name = NormalizeName(string.IsNullOrWhiteSpace(request.Name) ? request.File?.FileName : request.Name,
            MaximumFileNameLength, "Der Dateiname");
        if (request.Conflict is not (null or "" or "replace" or "keepBoth"))
            throw new ArgumentException("Conflict must be replace or keepBoth.");
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        EnsureTarget(tree, request.FolderId);
        EnsureExpiry(tree, request.ExpiresOn);
        var siblings = await FileNamesAsync(organizationId, request.FolderId, cancellationToken);
        var existing = siblings.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        var replacing = existing is not null && request.Conflict == "replace";
        if (existing is not null && !replacing)
        {
            if (request.Conflict != "keepBoth") throw new InvalidOperationException(FileNameConflict(name));
            name = UniqueName(name, siblings.Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        }
        var mimeType = string.IsNullOrWhiteSpace(request.File?.ContentType)
            ? "application/octet-stream" : request.File.ContentType.Trim();
        if (mimeType.Length > 200) mimeType = "application/octet-stream";

        // Der Inhalt liegt vor den Datenbankänderungen auf dem Datenträger; scheitert der Speicher, bleibt die Datenbank unverändert.
        var storageKey = Guid.NewGuid().ToString("N");
        var stored = await WriteContentAsync(storageKey, content, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        try
        {
            FileEntry file;
            string? replacedKey = null;
            if (replacing)
            {
                file = await FindFileAsync(organizationId, existing!.FileEntryId, cancellationToken);
                replacedKey = file.ContentSha256 is null ? null : file.StorageKey;
                file.Content = null;
                file.StorageKey = storageKey;
                file.ContentSha256 = stored.Sha256;
                file.MimeType = mimeType;
                file.SizeBytes = stored.SizeBytes;
                file.UploadedBy = actorId;
                file.ModifiedAt = now;
                // Der Platzhalter ohne geladenen Inhalt gilt als unverändert; der alte Datenbankinhalt muss ausdrücklich geleert werden.
                db.Entry(file).Property(item => item.Content).IsModified = true;
                AddAudit(organizationId, actorId, "FileEntry", file.FileEntryId, "FileUpdated", "Dateiinhalt ersetzt.");
            }
            else
            {
                file = new FileEntry
                {
                    FileEntryId = Guid.NewGuid(), OrganizationId = organizationId, FolderId = request.FolderId, Name = name,
                    StorageKey = storageKey, MimeType = mimeType, SizeBytes = stored.SizeBytes, ContentSha256 = stored.Sha256,
                    Content = null, UploadedBy = actorId, ExpiresOn = request.ExpiresOn, CreatedAt = now, ModifiedAt = now
                };
                db.FileEntries.Add(file);
                AddAudit(organizationId, actorId, "FileEntry", file.FileEntryId, "FileUploaded", "Datei hochgeladen.");
            }
            await SaveAsync(cancellationToken);
            if (replacedKey is not null) contents.Delete(replacedKey);
            return (await DescribeFilesAsync(tree, organizationId, [file], cancellationToken))[0];
        }
        catch
        {
            contents.Delete(storageKey);
            throw;
        }
    }

    /// <summary>Schreibt den Inhalt in die Dateiablage und übersetzt eine Größenüberschreitung in eine fachliche Meldung.</summary>
    private async Task<StoredFileContent> WriteContentAsync(string storageKey, Stream content, CancellationToken cancellationToken)
    {
        try
        {
            return await contents.WriteAsync(storageKey, content, MaxFileSizeBytes, cancellationToken);
        }
        catch (FileContentTooLargeException)
        {
            throw new ArgumentException($"Die Datei überschreitet die maximale Größe von {FormatLimit(MaxFileSizeBytes)}.");
        }
    }

    /// <inheritdoc />
    public async Task<FileEntryResponse> UpdateFileAsync(
        Guid organizationId, Guid actorId, Guid fileEntryId, UpdateFileRequest request, CancellationToken cancellationToken)
    {
        if (request.FolderId is not null && request.ClearFolder)
            throw new ArgumentException("Zielordner und oberste Ebene können nicht gleichzeitig angegeben werden.");
        if (request.ExpiresOn is not null && request.ClearExpiresOn)
            throw new ArgumentException("Das Ablaufdatum kann nicht gleichzeitig gesetzt und entfernt werden.");
        var file = await FindFileAsync(organizationId, fileEntryId, cancellationToken);
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var name = request.Name is null ? file.Name : NormalizeName(request.Name, MaximumFileNameLength, "Der Dateiname");
        var folderId = request.ClearFolder ? null : request.FolderId ?? file.FolderId;
        var expiresOn = request.ClearExpiresOn ? null : request.ExpiresOn ?? file.ExpiresOn;
        if (folderId != file.FolderId) EnsureTarget(tree, folderId);
        if (expiresOn != file.ExpiresOn) EnsureExpiry(tree, expiresOn);
        if (name != file.Name || folderId != file.FolderId)
        {
            var siblings = await FileNamesAsync(organizationId, folderId, cancellationToken);
            if (siblings.Any(item => item.FileEntryId != fileEntryId &&
                    string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(FileNameConflict(name));
        }
        if (name != file.Name)
        {
            file.Name = name;
            file.ModifiedAt = DateTimeOffset.UtcNow;
            AddAudit(organizationId, actorId, "FileEntry", fileEntryId, "FileUpdated", "Datei umbenannt.");
        }
        if (folderId != file.FolderId)
        {
            file.FolderId = folderId;
            AddAudit(organizationId, actorId, "FileEntry", fileEntryId, "FileMoved", "Datei verschoben.");
        }
        ApplyExpiry(organizationId, actorId, file, expiresOn);
        await SaveAsync(cancellationToken);
        return (await DescribeFilesAsync(tree, organizationId, [file], cancellationToken))[0];
    }

    /// <inheritdoc />
    public async Task MoveAsync(
        Guid organizationId, Guid actorId, FileMoveRequest request, CancellationToken cancellationToken)
    {
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var (fileIds, folderIds) = ReadSelection(tree, request);
        EnsureTarget(tree, request.TargetFolderId);
        var files = await FindFilesAsync(organizationId, fileIds, cancellationToken);
        var folders = await db.FileFolders.Where(folder => folder.OrganizationId == organizationId &&
            folderIds.Contains(folder.FileFolderId)).ToListAsync(cancellationToken);
        foreach (var folder in folders) EnsureOutside(tree, folder, request.TargetFolderId);

        var folderNames = tree.Children(request.TargetFolderId).Where(folder => !folderIds.Contains(folder.FileFolderId))
            .Select(folder => folder.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
            if (!folderNames.Add(folder.Name)) throw new InvalidOperationException(FolderNameConflict(folder.Name));
        var fileNames = (await FileNamesAsync(organizationId, request.TargetFolderId, cancellationToken))
            .Where(item => !fileIds.Contains(item.FileEntryId)).Select(item => item.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
            if (!fileNames.Add(file.Name)) throw new InvalidOperationException(FileNameConflict(file.Name));

        foreach (var folder in folders.Where(folder => folder.ParentFolderId != request.TargetFolderId))
        {
            folder.ParentFolderId = request.TargetFolderId;
            AddAudit(organizationId, actorId, "FileFolder", folder.FileFolderId, "FolderMoved", "Ordner verschoben.");
        }
        foreach (var file in files.Where(file => file.FolderId != request.TargetFolderId))
        {
            file.FolderId = request.TargetFolderId;
            AddAudit(organizationId, actorId, "FileEntry", file.FileEntryId, "FileMoved", "Datei verschoben.");
        }
        await SaveAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(
        Guid organizationId, Guid actorId, FileSelectionRequest request, CancellationToken cancellationToken)
    {
        if (!request.Confirmed) throw new ArgumentException("Das Löschen muss bestätigt werden.");
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var (selectedFileIds, selectedFolderIds) = ReadSelection(tree, request);
        var selectedFiles = await FindFilesAsync(organizationId, selectedFileIds, cancellationToken);
        var folderIds = selectedFolderIds.SelectMany(tree.Subtree).Select(folder => folder.FileFolderId).ToHashSet();
        var folders = await db.FileFolders.Where(folder => folder.OrganizationId == organizationId &&
            folderIds.Contains(folder.FileFolderId)).ToListAsync(cancellationToken);
        var containedIds = await db.FileEntries.Where(file => file.OrganizationId == organizationId &&
                file.FolderId != null && folderIds.Contains(file.FolderId.Value))
            .Select(file => file.FileEntryId).ToListAsync(cancellationToken);
        var containedFiles = await FindFilesAsync(organizationId, containedIds.ToHashSet(), cancellationToken);
        var files = selectedFiles.Concat(containedFiles).DistinctBy(file => file.FileEntryId).ToArray();
        var fileIds = files.Select(file => file.FileEntryId).ToHashSet();
        db.FileShares.RemoveRange(await db.FileShares.Where(share => share.OrganizationId == organizationId &&
            ((share.FileEntryId != null && fileIds.Contains(share.FileEntryId.Value)) ||
             (share.FileFolderId != null && folderIds.Contains(share.FileFolderId.Value)))).ToListAsync(cancellationToken));
        db.FileEntries.RemoveRange(files);
        db.FileFolders.RemoveRange(folders);
        foreach (var file in files)
            AddAudit(organizationId, actorId, "FileEntry", file.FileEntryId, "FileDeleted", $"Datei gelöscht: {file.Name}");
        foreach (var folder in folders)
            AddAudit(organizationId, actorId, "FileFolder", folder.FileFolderId, "FolderDeleted", $"Ordner gelöscht: {folder.Name}");
        await SaveAsync(cancellationToken);
        foreach (var file in files.Where(item => item.ContentSha256 is not null)) contents.Delete(file.StorageKey);
    }

    /// <inheritdoc />
    public async Task SetExpiryAsync(
        Guid organizationId, Guid actorId, FileExpiryRequest request, CancellationToken cancellationToken)
    {
        if (request.FileEntryIds is not { Count: > 0 }) throw new ArgumentException("Wählen Sie mindestens eine Datei aus.");
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        EnsureExpiry(tree, request.ExpiresOn);
        foreach (var file in await FindFilesAsync(organizationId, request.FileEntryIds.ToHashSet(), cancellationToken))
            ApplyExpiry(organizationId, actorId, file, request.ExpiresOn);
        await SaveAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FileDownloadContent?> GetDownloadAsync(
        Guid organizationId, Guid fileEntryId, CancellationToken cancellationToken)
    {
        var file = await db.FileEntries.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.FileEntryId == fileEntryId)
            .Select(item => new { item.FileEntryId, item.Name, item.MimeType, item.StorageKey, item.ContentSha256, item.Content })
            .SingleOrDefaultAsync(cancellationToken);
        return file is null ? null : new FileDownloadContent(file.FileEntryId, file.Name, file.MimeType,
            contents.OpenContent(file.StorageKey, file.ContentSha256, file.Content));
    }

    /// <inheritdoc />
    public async Task<FileDownloadContent?> GetPublicDownloadAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var file = await db.FileEntries.AsNoTracking().Where(item => item.PublicToken == token)
            .Select(item => new { item.FileEntryId, item.OrganizationId, item.ExpiresOn })
            .SingleOrDefaultAsync(cancellationToken);
        if (file is null) return null;
        var today = FileTree.CurrentDay(await FileTree.TimeZoneAsync(db, file.OrganizationId, cancellationToken));
        return file.ExpiresOn < today ? null
            : await GetDownloadAsync(file.OrganizationId, file.FileEntryId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FileBatchDownload> CreateBatchDownloadAsync(
        Guid organizationId, FileSelectionRequest request, CancellationToken cancellationToken)
    {
        if (!request.Confirmed) throw new ArgumentException("Der Sammeldownload muss bestätigt werden.");
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var (fileIds, folderIds) = ReadSelection(tree, request);
        var selected = await db.FileEntries.AsNoTracking()
            .Where(file => file.OrganizationId == organizationId && fileIds.Contains(file.FileEntryId))
            .Select(WithoutContent).ToListAsync(cancellationToken);
        if (selected.Count != fileIds.Count) throw new KeyNotFoundException(FileMissing);

        // Das Archiv entsteht auf dem Datenträger, damit große Auswahlen nicht den Arbeitsspeicher füllen.
        var output = new FileStream(Path.Combine(Path.GetTempPath(), $"weverein-{Guid.NewGuid():N}.zip"), FileMode.CreateNew,
            FileAccess.ReadWrite, System.IO.FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                var rootNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var folder in folderIds.Select(id => tree.Find(id)!)
                    .Where(folder => !tree.Chain(folder.ParentFolderId).Any(parent => folderIds.Contains(parent.FileFolderId))))
                    await AddFolderAsync(archive, tree, folder, "", rootNames, cancellationToken);
                foreach (var file in selected
                    .Where(file => !tree.Chain(file.FolderId).Any(parent => folderIds.Contains(parent.FileFolderId))))
                    await AddFileAsync(archive, file, "", rootNames, cancellationToken);
            }
            output.Position = 0;
            return new FileBatchDownload("dateien.zip", "application/zip", output);
        }
        catch
        {
            await output.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<FileSharesResponse> GetFileSharesAsync(
        Guid organizationId, Guid fileEntryId, CancellationToken cancellationToken)
    {
        var file = await FindFileAsync(organizationId, fileEntryId, cancellationToken);
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        return DescribeShares(tree, tree.OwnFileGroups(fileEntryId), file.FolderId);
    }

    /// <inheritdoc />
    public async Task<FileSharesResponse> GetFolderSharesAsync(
        Guid organizationId, Guid folderId, CancellationToken cancellationToken)
    {
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var folder = tree.Find(folderId) ?? throw new KeyNotFoundException(FolderMissing);
        return DescribeShares(tree, tree.OwnFolderGroups(folderId), folder.ParentFolderId);
    }

    /// <inheritdoc />
    public async Task<FileSharesResponse> SetFileSharesAsync(
        Guid organizationId, Guid actorId, Guid fileEntryId, FileSharesRequest request, CancellationToken cancellationToken)
    {
        await FindFileAsync(organizationId, fileEntryId, cancellationToken);
        await ReplaceSharesAsync(organizationId, actorId, fileEntryId, null, request, cancellationToken);
        return await GetFileSharesAsync(organizationId, fileEntryId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FileSharesResponse> SetFolderSharesAsync(
        Guid organizationId, Guid actorId, Guid folderId, FileSharesRequest request, CancellationToken cancellationToken)
    {
        if (!await db.FileFolders.AnyAsync(folder => folder.OrganizationId == organizationId &&
                folder.FileFolderId == folderId, cancellationToken))
            throw new KeyNotFoundException(FolderMissing);
        await ReplaceSharesAsync(organizationId, actorId, null, folderId, request, cancellationToken);
        return await GetFolderSharesAsync(organizationId, folderId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FileEntryResponse> CreatePublicLinkAsync(
        Guid organizationId, Guid actorId, Guid fileEntryId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Der öffentliche Link muss bestätigt werden.");
        var file = await FindFileAsync(organizationId, fileEntryId, cancellationToken);
        if (file.PublicToken is null)
        {
            file.PublicToken = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            AddAudit(organizationId, actorId, "FileEntry", fileEntryId, "FilePublicLinkCreated", "Öffentlicher Link erstellt.");
            await SaveAsync(cancellationToken);
        }
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        return (await DescribeFilesAsync(tree, organizationId, [file], cancellationToken))[0];
    }

    /// <inheritdoc />
    public async Task RevokePublicLinkAsync(
        Guid organizationId, Guid actorId, Guid fileEntryId, CancellationToken cancellationToken)
    {
        var file = await FindFileAsync(organizationId, fileEntryId, cancellationToken);
        if (file.PublicToken is null) return;
        file.PublicToken = null;
        AddAudit(organizationId, actorId, "FileEntry", fileEntryId, "FilePublicLinkRevoked", "Öffentlicher Link deaktiviert.");
        await SaveAsync(cancellationToken);
    }

    /// <summary>Lädt eine Datei der Organisation ohne Inhalt zur Bearbeitung.</summary>
    private async Task<FileEntry> FindFileAsync(Guid organizationId, Guid fileEntryId, CancellationToken cancellationToken) =>
        (await FindFilesAsync(organizationId, [fileEntryId], cancellationToken))[0];

    /// <summary>Lädt Dateien ohne Inhalt zur Bearbeitung und verlangt, dass alle vorhanden sind.</summary>
    private async Task<IReadOnlyList<FileEntry>> FindFilesAsync(
        Guid organizationId, HashSet<Guid> fileIds, CancellationToken cancellationToken)
    {
        if (fileIds.Count == 0) return [];
        var rows = await db.FileEntries.AsNoTracking()
            .Where(file => file.OrganizationId == organizationId && fileIds.Contains(file.FileEntryId))
            .Select(WithoutContent).ToListAsync(cancellationToken);
        if (rows.Count != fileIds.Count) throw new KeyNotFoundException(FileMissing);
        return rows.Select(row =>
        {
            if (db.FileEntries.Local.FirstOrDefault(item => item.FileEntryId == row.FileEntryId) is { } tracked) return tracked;
            db.FileEntries.Attach(row);
            return row;
        }).ToArray();
    }

    /// <summary>Liest Kennungen und Namen der Dateien eines Ordners für Konfliktprüfungen.</summary>
    private async Task<IReadOnlyList<FileName>> FileNamesAsync(
        Guid organizationId, Guid? folderId, CancellationToken cancellationToken) =>
        await db.FileEntries.AsNoTracking().Where(file => file.OrganizationId == organizationId && file.FolderId == folderId)
            .Select(file => new FileName(file.FileEntryId, file.Name)).ToListAsync(cancellationToken);

    /// <summary>Zählt die direkt enthaltenen Dateien je Ordner.</summary>
    private async Task<Dictionary<Guid, int>> FileCountsAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.FileEntries.AsNoTracking().Where(file => file.OrganizationId == organizationId && file.FolderId != null)
            .GroupBy(file => file.FolderId!.Value).Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Key, item => item.Count, cancellationToken);

    /// <summary>Prüft die Auswahl einer Sammelaktion und die Existenz aller gewählten Ordner.</summary>
    private static (HashSet<Guid> FileIds, HashSet<Guid> FolderIds) ReadSelection(FileTree tree, FileSelectionRequest request)
    {
        var fileIds = (request.FileEntryIds ?? []).ToHashSet();
        var folderIds = (request.FileFolderIds ?? []).ToHashSet();
        if (fileIds.Count + folderIds.Count == 0)
            throw new ArgumentException("Wählen Sie mindestens eine Datei oder einen Ordner aus.");
        if (folderIds.Any(id => tree.Find(id) is null)) throw new KeyNotFoundException(FolderMissing);
        return (fileIds, folderIds);
    }

    /// <summary>Verlangt einen vorhandenen Zielordner oder die oberste Ebene.</summary>
    private static void EnsureTarget(FileTree tree, Guid? folderId)
    {
        if (folderId is { } id && tree.Find(id) is null) throw new ArgumentException("Der Zielordner ist nicht vorhanden.");
    }

    /// <summary>Verhindert, dass ein Ordner in sich selbst oder einen seiner Unterordner gelangt.</summary>
    private static void EnsureOutside(FileTree tree, FileFolder folder, Guid? targetId)
    {
        if (tree.Chain(targetId).Any(parent => parent.FileFolderId == folder.FileFolderId))
            throw new ArgumentException($"Der Ordner „{folder.Name}“ kann nicht in sich selbst oder einen seiner Unterordner verschoben werden.");
    }

    /// <summary>Verlangt einen im Zielordner noch nicht vergebenen Ordnernamen.</summary>
    private static void EnsureFolderNameFree(FileTree tree, Guid? parentId, string name, IReadOnlyCollection<Guid> ignoredIds)
    {
        if (tree.Children(parentId).Any(folder => !ignoredIds.Contains(folder.FileFolderId) &&
                string.Equals(folder.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(FolderNameConflict(name));
    }

    /// <summary>Lehnt ein Ablaufdatum vor dem aktuellen Tag der Organisation ab.</summary>
    private static void EnsureExpiry(FileTree tree, DateOnly? expiresOn)
    {
        if (tree.IsExpired(expiresOn)) throw new ArgumentException("Das Ablaufdatum darf nicht in der Vergangenheit liegen.");
    }

    /// <summary>Übernimmt ein geändertes Ablaufdatum und protokolliert die Änderung.</summary>
    private void ApplyExpiry(Guid organizationId, Guid actorId, FileEntry file, DateOnly? expiresOn)
    {
        if (file.ExpiresOn == expiresOn) return;
        file.ExpiresOn = expiresOn;
        AddAudit(organizationId, actorId, "FileEntry", file.FileEntryId, "FileExpiryChanged",
            expiresOn is { } date ? $"Ablaufdatum gesetzt: {date:dd.MM.yyyy}" : "Ablaufdatum entfernt.");
    }

    /// <summary>Gleicht die eigenen Freigaben einer Datei oder eines Ordners mit der gewünschten Gruppenliste ab.</summary>
    private async Task ReplaceSharesAsync(
        Guid organizationId, Guid actorId, Guid? fileEntryId, Guid? folderId, FileSharesRequest request,
        CancellationToken cancellationToken)
    {
        if (request.GroupIds is null) throw new ArgumentException("GroupIds is required.");
        var wanted = request.GroupIds.ToHashSet();
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        var current = await db.FileShares.Where(share => share.OrganizationId == organizationId &&
            share.FileEntryId == fileEntryId && share.FileFolderId == folderId).ToListAsync(cancellationToken);
        var added = wanted.Except(current.Select(share => share.GroupId)).ToArray();
        if (added.Any(id => !tree.IsActive(id)))
            throw new ArgumentException("Mindestens eine ausgewählte Gruppe ist in dieser Organisation nicht verfügbar.");
        var (entityType, entityId) = fileEntryId is { } id ? ("FileEntry", id) : ("FileFolder", folderId!.Value);
        foreach (var share in current.Where(share => !wanted.Contains(share.GroupId)))
        {
            db.FileShares.Remove(share);
            AddAudit(organizationId, actorId, entityType, entityId, "FileShareRevoked",
                $"Gruppenfreigabe entfernt: {tree.Describe([share.GroupId]).FirstOrDefault()?.Name ?? "Gelöschte Gruppe"}");
        }
        foreach (var groupId in added)
        {
            db.FileShares.Add(new FileShare
            {
                FileShareId = Guid.NewGuid(), OrganizationId = organizationId, FileEntryId = fileEntryId,
                FileFolderId = folderId, GroupId = groupId, CreatedBy = actorId, CreatedAt = DateTimeOffset.UtcNow
            });
            AddAudit(organizationId, actorId, entityType, entityId, "FileShared",
                $"Gruppenfreigabe erteilt: {tree.Describe([groupId])[0].Name}");
        }
        await SaveAsync(cancellationToken);
    }

    /// <summary>Stellt eigene, geerbte und auswählbare Gruppen zusammen.</summary>
    private static FileSharesResponse DescribeShares(FileTree tree, IReadOnlyList<Guid> own, Guid? parentId) => new(
        tree.Describe(own),
        tree.Chain(parentId).SelectMany(folder => tree.Describe(tree.OwnFolderGroups(folder.FileFolderId))
            .Select(group => new InheritedFileShareResponse(group, folder.FileFolderId, folder.Name))).ToArray(),
        tree.AvailableGroups());

    /// <summary>Lädt einen gespeicherten Ordner mit seinen aktuellen Anzeigeangaben.</summary>
    private async Task<FileFolderResponse> FolderResponseAsync(
        Guid organizationId, Guid folderId, CancellationToken cancellationToken)
    {
        var tree = await FileTree.LoadAsync(db, organizationId, cancellationToken);
        return (await DescribeFoldersAsync(tree, organizationId, [tree.Find(folderId)!], cancellationToken))[0];
    }

    /// <summary>Ergänzt Ordner um Pfad, Anzahl direkter Einträge und Freigaben.</summary>
    private async Task<IReadOnlyList<FileFolderResponse>> DescribeFoldersAsync(
        FileTree tree, Guid organizationId, IReadOnlyCollection<FileFolder> folders, CancellationToken cancellationToken)
    {
        if (folders.Count == 0) return [];
        var counts = await FileCountsAsync(organizationId, cancellationToken);
        return folders.OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(folder => new FileFolderResponse(folder.FileFolderId, folder.Name, folder.ParentFolderId,
                tree.Location(folder.ParentFolderId),
                counts.GetValueOrDefault(folder.FileFolderId) + tree.Children(folder.FileFolderId).Count(), folder.ModifiedAt,
                tree.Describe(tree.FolderGroups(folder.FileFolderId)), tree.OwnFolderGroups(folder.FileFolderId))).ToArray();
    }

    /// <summary>Ergänzt Dateien um Pfad, hochladendes Konto, Ablaufstatus, Link und Freigaben.</summary>
    private async Task<IReadOnlyList<FileEntryResponse>> DescribeFilesAsync(
        FileTree tree, Guid organizationId, IReadOnlyCollection<FileEntry> files, CancellationToken cancellationToken)
    {
        if (files.Count == 0) return [];
        var uploaderIds = files.Select(file => file.UploadedBy).Distinct().ToArray();
        var uploaders = await db.Users.AsNoTracking()
            .Where(user => user.OrganizationId == organizationId && uploaderIds.Contains(user.Id))
            .Select(user => new { user.Id, user.FirstName, user.LastName, user.Email })
            .ToDictionaryAsync(user => user.Id,
                user => $"{user.FirstName} {user.LastName}".Trim() is { Length: > 0 } name ? name : user.Email ?? "Unbekannt",
                cancellationToken);
        return files.OrderBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(file => new FileEntryResponse(file.FileEntryId, file.Name, file.FolderId, tree.Location(file.FolderId),
                file.MimeType, file.SizeBytes, file.UploadedBy, uploaders.GetValueOrDefault(file.UploadedBy, "Unbekannt"),
                file.CreatedAt, file.ModifiedAt, file.ExpiresOn, tree.IsExpired(file.ExpiresOn),
                file.PublicToken is null ? null : $"/api/public/files/{file.PublicToken}/download",
                tree.Describe(tree.FileGroups(file.FileEntryId, file.FolderId)), tree.OwnFileGroups(file.FileEntryId))).ToArray();
    }

    /// <summary>Schreibt einen Ordner mit allen Unterordnern und Dateien in das Archiv.</summary>
    private async Task AddFolderAsync(
        ZipArchive archive, FileTree tree, FileFolder folder, string prefix, HashSet<string> usedNames,
        CancellationToken cancellationToken)
    {
        var path = $"{prefix}{UniqueName(SanitizeEntryName(folder.Name), usedNames)}/";
        archive.CreateEntry(path);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var child in tree.Children(folder.FileFolderId))
            await AddFolderAsync(archive, tree, child, path, names, cancellationToken);
        var files = await db.FileEntries.AsNoTracking()
            .Where(file => file.OrganizationId == folder.OrganizationId && file.FolderId == folder.FileFolderId)
            .Select(WithoutContent).ToListAsync(cancellationToken);
        foreach (var file in files) await AddFileAsync(archive, file, path, names, cancellationToken);
    }

    /// <summary>Schreibt den einzeln geladenen Inhalt einer Datei in das Archiv.</summary>
    private async Task AddFileAsync(
        ZipArchive archive, FileEntry file, string prefix, HashSet<string> usedNames, CancellationToken cancellationToken)
    {
        var source = await db.FileEntries.AsNoTracking().Where(item => item.FileEntryId == file.FileEntryId)
            .Select(item => new { item.StorageKey, item.ContentSha256, item.Content })
            .SingleOrDefaultAsync(cancellationToken) ?? throw new KeyNotFoundException(FileMissing);
        var entry = archive.CreateEntry(prefix + UniqueName(SanitizeEntryName(file.Name), usedNames), CompressionLevel.Optimal);
        await using var content = contents.OpenContent(source.StorageKey, source.ContentSha256, source.Content);
        await using var stream = entry.Open();
        await content.CopyToAsync(stream, cancellationToken);
    }

    /// <summary>Speichert die Änderung und meldet zwischenzeitliche Änderungen anderer Konten als Konflikt.</summary>
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException ||
            exception.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            throw new InvalidOperationException(
                "Der Inhalt wurde zwischenzeitlich geändert. Laden Sie die Ansicht neu und versuchen Sie es erneut.", exception);
        }
    }

    /// <summary>Entfernt umgebende Leerzeichen und prüft Pflichtangabe und Länge eines Namens.</summary>
    private static string NormalizeName(string? value, int maximumLength, string label)
    {
        var name = value?.Trim() ?? "";
        if (name.Length == 0) throw new ArgumentException($"{label} ist erforderlich.");
        if (name.Length > maximumLength) throw new ArgumentException($"{label} darf höchstens {maximumLength} Zeichen lang sein.");
        return name;
    }

    /// <summary>Ersetzt Pfadbestandteile und unzulässige Zeichen für Archiveinträge.</summary>
    private static string SanitizeEntryName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        var sanitized = new string(name.Select(character => invalid.Contains(character) ? '_' : character).ToArray()).Trim();
        return sanitized.Trim('.').Length == 0 ? "_" : sanitized;
    }

    /// <summary>Vergibt bei bereits verwendetem Namen die nächste freie Nummer vor der Dateiendung.</summary>
    private static string UniqueName(string name, HashSet<string> usedNames)
    {
        if (usedNames.Add(name)) return name;
        var extension = Path.GetExtension(name);
        if (extension.Length > 50) extension = "";
        var stem = name[..^extension.Length];
        for (var counter = 2; ; counter++)
        {
            var suffix = $" ({counter}){extension}";
            var candidate = stem[..Math.Min(stem.Length, MaximumFileNameLength - suffix.Length)] + suffix;
            if (usedNames.Add(candidate)) return candidate;
        }
    }

    /// <summary>Formatiert die Speichergrenze für Fehlermeldungen.</summary>
    private static string FormatLimit(long bytes) => bytes % (1024 * 1024) == 0 ? $"{bytes / (1024 * 1024)} MiB" : $"{bytes} Bytes";

    /// <summary>Beschreibt einen Namenskonflikt zwischen Dateien.</summary>
    private static string FileNameConflict(string name) => $"Eine Datei mit dem Namen „{name}“ ist in diesem Ordner bereits vorhanden.";

    /// <summary>Beschreibt einen Namenskonflikt zwischen Ordnern.</summary>
    private static string FolderNameConflict(string name) => $"Ein Ordner mit dem Namen „{name}“ ist hier bereits vorhanden.";

    /// <summary>Ergänzt einen Änderungsprotokolleintrag für Dateien und Ordner.</summary>
    private void AddAudit(
        Guid organizationId, Guid actorId, string entityType, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = summary
        });

    /// <summary>Verbindet Dateikennung und Name für Konfliktprüfungen.</summary>
    private sealed record FileName(Guid FileEntryId, string Name);
}
