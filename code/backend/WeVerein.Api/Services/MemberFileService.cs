using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;

namespace WeVerein.Api.Services;

/// <summary>Stellt Mitgliedern freigegebene, nicht abgelaufene Vereinsdateien schreibgeschützt bereit.</summary>
public interface IMemberFileService
{
    /// <summary>Listet zugängliche Ordner und Dateien einer Ebene oder durchsucht alle zugänglichen Ebenen.</summary>
    Task<MemberFileListResponse> GetFilesAsync(
        Guid memberAccountId, Guid? folderId, string? search, CancellationToken cancellationToken);

    /// <summary>Liefert den Inhalt einer zugänglichen Datei oder null.</summary>
    Task<FileDownloadContent?> GetDownloadAsync(Guid memberAccountId, Guid fileEntryId, CancellationToken cancellationToken);
}

/// <summary>Begrenzt jeden Abruf auf aktuelle Gruppenzuordnungen, wirksame Freigaben und das Ablaufdatum.</summary>
public sealed class MemberFileService(WeVereinDbContext db, IFileContentStore contents) : IMemberFileService
{
    /// <inheritdoc />
    public async Task<MemberFileListResponse> GetFilesAsync(
        Guid memberAccountId, Guid? folderId, string? search, CancellationToken cancellationToken)
    {
        var (organizationId, tree, groupIds) = await LoadContextAsync(memberAccountId, cancellationToken);
        var folders = tree.Folders.Where(folder => tree.FolderGroups(folder.FileFolderId).Overlaps(groupIds)).ToArray();
        var folderIds = folders.Select(folder => folder.FileFolderId).ToHashSet();
        if (folderId is { } id && !folderIds.Contains(id)) throw new KeyNotFoundException("Der Ordner ist nicht vorhanden.");
        var files = (await db.FileEntries.AsNoTracking().Where(file => file.OrganizationId == organizationId &&
                (file.ExpiresOn == null || file.ExpiresOn >= tree.Today))
            .Select(file => new
            {
                file.FolderId,
                Response = new MemberFileResponse(file.FileEntryId, file.Name, file.MimeType, file.SizeBytes, file.ModifiedAt, file.ExpiresOn)
            }).ToListAsync(cancellationToken))
            .Where(file => file.FolderId is { } parent && folderIds.Contains(parent) ||
                tree.OwnFileGroups(file.Response.FileEntryId).Any(group => tree.IsActive(group) && groupIds.Contains(group)));

        var term = search?.Trim() ?? "";
        // Einträge ohne zugänglichen übergeordneten Ordner erscheinen auf der obersten Ebene.
        var visibleFolders = folders.Where(folder => term.Length > 0
            ? folder.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            : VisibleParent(folder.ParentFolderId, folderIds) == folderId);
        var visibleFiles = files.Where(file => term.Length > 0
            ? file.Response.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            : VisibleParent(file.FolderId, folderIds) == folderId);
        return new MemberFileListResponse(
            visibleFolders.OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(folder => new FileFolderReference(folder.FileFolderId, folder.Name)).ToArray(),
            visibleFiles.Select(file => file.Response)
                .OrderBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase).ToArray());
    }

    /// <inheritdoc />
    public async Task<FileDownloadContent?> GetDownloadAsync(
        Guid memberAccountId, Guid fileEntryId, CancellationToken cancellationToken)
    {
        var (organizationId, tree, groupIds) = await LoadContextAsync(memberAccountId, cancellationToken);
        var query = db.FileEntries.AsNoTracking()
            .Where(file => file.OrganizationId == organizationId && file.FileEntryId == fileEntryId);
        var file = await query.Select(item => new { item.FolderId, item.ExpiresOn }).SingleOrDefaultAsync(cancellationToken);
        if (file is null || tree.IsExpired(file.ExpiresOn) || !tree.FileGroups(fileEntryId, file.FolderId).Overlaps(groupIds))
            return null;
        var content = await query.Select(item => new
            {
                item.FileEntryId, item.Name, item.MimeType, item.StorageKey, item.ContentSha256, item.Content
            }).SingleOrDefaultAsync(cancellationToken);
        return content is null ? null : new FileDownloadContent(content.FileEntryId, content.Name, content.MimeType,
            contents.OpenContent(content.StorageKey, content.ContentSha256, content.Content));
    }

    /// <summary>Lädt Organisation, Ordnerstruktur und die am aktuellen Tag gültigen Gruppen des Mitglieds.</summary>
    private async Task<(Guid OrganizationId, FileTree Tree, HashSet<Guid> GroupIds)> LoadContextAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await MemberPortalAccess.LoadAccountAsync(db, memberAccountId, cancellationToken);
        var member = await MemberPortalAccess.LoadActiveMemberAsync(db, account, cancellationToken);
        var tree = await FileTree.LoadAsync(db, account.OrganizationId, cancellationToken);
        var groupIds = await db.GroupAssignments.AsNoTracking().Where(item =>
                item.OrganizationId == account.OrganizationId && item.MemberId == member.MemberId &&
                (item.ValidFrom == null || item.ValidFrom <= tree.Today) &&
                (item.ValidUntil == null || item.ValidUntil >= tree.Today))
            .Select(item => item.GroupId).ToListAsync(cancellationToken);
        return (account.OrganizationId, tree, groupIds.ToHashSet());
    }

    /// <summary>Liefert den übergeordneten Ordner nur, wenn das Mitglied ihn sehen darf.</summary>
    private static Guid? VisibleParent(Guid? parentId, HashSet<Guid> visibleIds) =>
        parentId is { } id && visibleIds.Contains(id) ? id : null;
}
