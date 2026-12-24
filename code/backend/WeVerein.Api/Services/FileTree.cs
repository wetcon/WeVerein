using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Bildet Ordnerstruktur und Gruppenfreigaben einer Organisation ab und ermittelt den wirksamen Zugriff.</summary>
internal sealed class FileTree
{
    /// <summary>Bezeichnung der obersten Ebene in Pfadangaben.</summary>
    public const string RootName = "Dateien";

    private readonly Dictionary<Guid, FileFolder> folders;
    private readonly ILookup<Guid?, FileFolder> children;
    private readonly Dictionary<Guid, Group> groups;
    private readonly ILookup<Guid, Guid> folderShares;
    private readonly ILookup<Guid, Guid> fileShares;

    /// <summary>Verknüpft die geladenen Datensätze zu schnell durchsuchbaren Strukturen.</summary>
    private FileTree(
        IReadOnlyList<FileFolder> folders, IReadOnlyList<Group> groups,
        IReadOnlyList<Domain.FileShare> shares, string timeZone)
    {
        this.folders = folders.ToDictionary(folder => folder.FileFolderId);
        this.groups = groups.ToDictionary(group => group.GroupId);
        children = folders.ToLookup(folder => folder.ParentFolderId);
        folderShares = shares.Where(share => share.FileFolderId != null)
            .ToLookup(share => share.FileFolderId!.Value, share => share.GroupId);
        fileShares = shares.Where(share => share.FileEntryId != null)
            .ToLookup(share => share.FileEntryId!.Value, share => share.GroupId);
        TimeZone = timeZone;
        Today = CurrentDay(timeZone);
    }

    /// <summary>Die Zeitzone der Organisation.</summary>
    public string TimeZone { get; }

    /// <summary>Der aktuelle Kalendertag in der Zeitzone der Organisation.</summary>
    public DateOnly Today { get; }

    /// <summary>Alle Ordner der Organisation.</summary>
    public IReadOnlyCollection<FileFolder> Folders => folders.Values;

    /// <summary>Lädt Ordner, Gruppen und Freigaben einer Organisation ohne Dateiinhalte.</summary>
    public static async Task<FileTree> LoadAsync(
        WeVereinDbContext db, Guid organizationId, CancellationToken cancellationToken)
    {
        var folders = await db.FileFolders.AsNoTracking()
            .Where(folder => folder.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var groups = await db.Groups.AsNoTracking()
            .Where(group => group.OrganizationId == organizationId && !group.IsDeleted).ToListAsync(cancellationToken);
        var shares = await db.FileShares.AsNoTracking()
            .Where(share => share.OrganizationId == organizationId).ToListAsync(cancellationToken);
        return new FileTree(folders, groups, shares, await TimeZoneAsync(db, organizationId, cancellationToken));
    }

    /// <summary>Liest die Zeitzone der Organisation oder verwendet UTC.</summary>
    public static async Task<string> TimeZoneAsync(
        WeVereinDbContext db, Guid organizationId, CancellationToken cancellationToken) =>
        await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleOrDefaultAsync(cancellationToken) is { Length: > 0 } zone ? zone : "UTC";

    /// <summary>Bestimmt den aktuellen Kalendertag in einer Zeitzone; unbekannte Zeitzonen gelten als UTC.</summary>
    public static DateOnly CurrentDay(string timeZone)
    {
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var found) ? found : TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
    }

    /// <summary>Liefert einen Ordner oder null, wenn er in der Organisation nicht existiert.</summary>
    public FileFolder? Find(Guid folderId) => folders.GetValueOrDefault(folderId);

    /// <summary>Liefert die direkten Unterordner eines Ordners oder der obersten Ebene.</summary>
    public IEnumerable<FileFolder> Children(Guid? folderId) => children[folderId];

    /// <summary>Liefert den Ordner und danach alle übergeordneten Ordner bis zur obersten Ebene.</summary>
    public IEnumerable<FileFolder> Chain(Guid? folderId)
    {
        var visited = new HashSet<Guid>();
        while (folderId is { } id && visited.Add(id) && folders.TryGetValue(id, out var folder))
        {
            yield return folder;
            folderId = folder.ParentFolderId;
        }
    }

    /// <summary>Liefert den Ordner mit allen Unterordnern sämtlicher Ebenen.</summary>
    public IReadOnlyList<FileFolder> Subtree(Guid folderId)
    {
        var result = new List<FileFolder>();
        if (Find(folderId) is not { } root) return result;
        var visited = new HashSet<Guid>();
        var pending = new Queue<FileFolder>([root]);
        while (pending.TryDequeue(out var folder))
        {
            if (!visited.Add(folder.FileFolderId)) continue;
            result.Add(folder);
            foreach (var child in Children(folder.FileFolderId)) pending.Enqueue(child);
        }
        return result;
    }

    /// <summary>Formatiert den vollständigen Pfad eines Ordners einschließlich der obersten Ebene.</summary>
    public string Location(Guid? folderId) =>
        string.Join(" / ", Chain(folderId).Select(folder => folder.Name).Append(RootName).Reverse());

    /// <summary>Liefert die eigenen Freigaben eines Ordners.</summary>
    public IReadOnlyList<Guid> OwnFolderGroups(Guid folderId) => folderShares[folderId].Where(groups.ContainsKey).ToArray();

    /// <summary>Liefert die eigenen Freigaben einer Datei.</summary>
    public IReadOnlyList<Guid> OwnFileGroups(Guid fileEntryId) => fileShares[fileEntryId].Where(groups.ContainsKey).ToArray();

    /// <summary>Vereinigt eigene und geerbte Freigaben eines Ordners auf aktive Gruppen.</summary>
    public HashSet<Guid> FolderGroups(Guid? folderId) =>
        Chain(folderId).SelectMany(folder => folderShares[folder.FileFolderId]).Where(IsActive).ToHashSet();

    /// <summary>Vereinigt die Freigaben einer Datei mit denen ihres Ordners auf aktive Gruppen.</summary>
    public HashSet<Guid> FileGroups(Guid fileEntryId, Guid? folderId)
    {
        var result = FolderGroups(folderId);
        result.UnionWith(fileShares[fileEntryId].Where(IsActive));
        return result;
    }

    /// <summary>Beschreibt Gruppen in der Reihenfolge Hauptverein, danach alphabetisch.</summary>
    public IReadOnlyList<FileGroupResponse> Describe(IEnumerable<Guid> groupIds) =>
        groupIds.Distinct().Where(groups.ContainsKey).Select(id => groups[id])
            .OrderByDescending(group => group.IsMainGroup).ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new FileGroupResponse(group.GroupId, group.Name, group.IsMainGroup, group.IsActive)).ToArray();

    /// <summary>Liefert alle Gruppen, die neu freigegeben werden können.</summary>
    public IReadOnlyList<FileGroupResponse> AvailableGroups() => Describe(groups.Keys.Where(IsActive));

    /// <summary>Prüft, ob die Gruppe vorhanden und aktiv ist.</summary>
    public bool IsActive(Guid groupId) => groups.TryGetValue(groupId, out var group) && group.IsActive;

    /// <summary>Prüft, ob ein Ablaufdatum in der Zeitzone der Organisation vollständig verstrichen ist.</summary>
    public bool IsExpired(DateOnly? expiresOn) => expiresOn < Today;
}
