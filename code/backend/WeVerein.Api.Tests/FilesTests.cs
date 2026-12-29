using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Ordnerstruktur, Upload, Gruppenfreigaben, Ablauf, öffentliche Links und den Mitgliederzugriff.</summary>
public sealed class FilesTests
{
    /// <summary>Prüft Pflichtname, Größe, Zielordner und die drei Verhaltensweisen bei gleichem Dateinamen.</summary>
    [Fact]
    public async Task UploadValidatesInputAndResolvesNameConflicts()
    {
        await using var test = await TestContext.CreateAsync(maxFileSizeBytes: 10);
        await Assert.ThrowsAsync<ArgumentException>(() => test.UploadAsync(" "));
        await Assert.ThrowsAsync<ArgumentException>(() => test.UploadAsync(new string('a', 301)));
        await Assert.ThrowsAsync<ArgumentException>(() => test.UploadAsync("groß.txt", content: "Elf Zeichen"));
        await Assert.ThrowsAsync<ArgumentException>(() => test.UploadAsync("a.txt", Guid.NewGuid()));
        Assert.Empty(await test.Db.FileEntries.ToListAsync());

        var group = await test.AddGroupAsync("Vorstand");
        var expiry = test.Today.AddDays(5);
        var original = await test.UploadAsync("Übersicht.txt", content: "Alt", expiresOn: expiry);
        Assert.Equal("Ada Lovelace", original.UploaderName);
        await test.Files.SetFileSharesAsync(test.OrganizationId, test.ActorId, original.FileEntryId,
            new FileSharesRequest { GroupIds = [group] }, default);
        var storageKey = (await test.Db.FileEntries.AsNoTracking().SingleAsync()).StorageKey;

        await Assert.ThrowsAsync<InvalidOperationException>(() => test.UploadAsync("übersicht.TXT"));
        var second = await test.UploadAsync("übersicht.txt", content: "Zwei", conflict: "keepBoth");
        Assert.Equal("übersicht (2).txt", second.Name);
        var replaced = await test.UploadAsync("übersicht.txt", content: "", conflict: "replace");
        Assert.Equal(original.FileEntryId, replaced.FileEntryId);
        Assert.Equal("Übersicht.txt", replaced.Name);
        Assert.Equal(expiry, replaced.ExpiresOn);
        Assert.Equal([group], replaced.OwnGroupIds);
        var stored = await test.Db.FileEntries.AsNoTracking().SingleAsync(file => file.FileEntryId == original.FileEntryId);
        Assert.Null(stored.Content);
        Assert.NotNull(stored.ContentSha256);
        Assert.Equal(0, stored.SizeBytes);
        Assert.NotEqual(storageKey, stored.StorageKey);
        Assert.Contains("FileUploaded", await test.ActionsAsync(original.FileEntryId));
        Assert.Contains("FileUpdated", await test.ActionsAsync(original.FileEntryId));
    }

    /// <summary>Prüft Verschachtelung, Namensregeln, Pfade, Suche und den Schutz vor Zyklen.</summary>
    [Fact]
    public async Task FoldersCanBeNestedSearchedRenamedAndMovedWithoutCycles()
    {
        await using var test = await TestContext.CreateAsync();
        var plans = await test.AddFolderAsync("Pläne");
        var year = await test.AddFolderAsync("2026", plans);
        var teams = await test.AddFolderAsync("Teams", year);
        await Assert.ThrowsAsync<InvalidOperationException>(() => test.AddFolderAsync("PLÄNE"));
        await Assert.ThrowsAsync<ArgumentException>(() => test.AddFolderAsync(" "));
        await Assert.ThrowsAsync<ArgumentException>(() => test.AddFolderAsync(new string('a', 201)));
        await test.AddFolderAsync("Pläne", teams);
        var file = await test.UploadAsync("Ölwechsel.pdf", teams);
        await test.UploadAsync("Satzung.pdf");

        var root = await test.ListAsync();
        Assert.Equal(["Pläne"], root.Folders.Select(folder => folder.Name));
        Assert.Equal(1, root.Folders[0].ItemCount);
        Assert.Equal(["Satzung.pdf"], root.Files.Select(item => item.Name));
        var nested = await test.ListAsync(teams);
        Assert.Equal(["Pläne", "2026", "Teams"], nested.Path.Select(item => item.Name));
        var search = await test.Files.GetFilesAsync(test.OrganizationId, null, "öl", false, default);
        Assert.Equal("Dateien / Pläne / 2026 / Teams", Assert.Single(search.Files).Location);
        Assert.Equal(2, (await test.Files.GetFilesAsync(test.OrganizationId, null, "pläne", false, default)).Folders.Count);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => test.ListAsync(Guid.NewGuid()));

        await Assert.ThrowsAsync<ArgumentException>(() => test.MoveAsync([], [plans], plans));
        await Assert.ThrowsAsync<ArgumentException>(() => test.MoveAsync([], [plans], teams));
        await Assert.ThrowsAsync<InvalidOperationException>(() => test.Files.UpdateFolderAsync(test.OrganizationId, test.ActorId,
            teams, new UpdateFolderRequest { Name = "pläne", ClearParentFolder = true }, default));
        test.Db.ChangeTracker.Clear();
        var renamed = await test.Files.UpdateFolderAsync(test.OrganizationId, test.ActorId, teams,
            new UpdateFolderRequest { Name = "Mannschaften", ClearParentFolder = true }, default);
        Assert.Null(renamed.ParentFolderId);
        Assert.Equal("Dateien / Mannschaften",
            (await test.ListAsync(teams)).Files.Single(item => item.FileEntryId == file.FileEntryId).Location);
        Assert.Equal(["FolderCreated", "FolderMoved", "FolderUpdated"], (await test.ActionsAsync(teams)).Order());
    }

    /// <summary>Prüft Umbenennen, vollständiges Verschieben und vollständiges Löschen samt Unterordnern und Freigaben.</summary>
    [Fact]
    public async Task BatchMoveAndDeleteAreCompleteOrRejected()
    {
        await using var test = await TestContext.CreateAsync();
        var group = await test.AddGroupAsync("Vorstand");
        var source = await test.AddFolderAsync("Quelle");
        var child = await test.AddFolderAsync("Unterordner", source);
        var target = await test.AddFolderAsync("Ziel");
        var first = await test.UploadAsync("eins.txt");
        var second = await test.UploadAsync("zwei.txt");
        var nested = await test.UploadAsync("drei.txt", child);
        var blocker = await test.UploadAsync("ZWEI.txt", target);
        await test.ShareFolderAsync(child, group);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            test.MoveAsync([first.FileEntryId, second.FileEntryId], [source], target));
        test.Db.ChangeTracker.Clear();
        Assert.Null((await test.Db.FileEntries.AsNoTracking().SingleAsync(file => file.FileEntryId == first.FileEntryId)).FolderId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => test.Files.UpdateFileAsync(test.OrganizationId, test.ActorId,
            second.FileEntryId, new UpdateFileRequest { FolderId = target }, default));
        await test.Files.UpdateFileAsync(test.OrganizationId, test.ActorId, blocker.FileEntryId,
            new UpdateFileRequest { Name = "vier.txt" }, default);
        await test.MoveAsync([first.FileEntryId, second.FileEntryId], [source], target);
        Assert.Equal(["eins.txt", "vier.txt", "zwei.txt"], (await test.ListAsync(target)).Files.Select(file => file.Name));
        Assert.Equal("Ziel", (await test.ListAsync(child)).Path[0].Name);
        // Verschieben ohne geladenen Inhalt darf den gespeicherten Inhalt nicht verändern.
        Assert.Equal("Inhalt", Encoding.UTF8.GetString(await ReadAllAsync(await test.Files.GetDownloadAsync(test.OrganizationId, nested.FileEntryId, default))));
        Assert.Contains("FileMoved", await test.ActionsAsync(first.FileEntryId));

        await Assert.ThrowsAsync<ArgumentException>(() => test.DeleteAsync([], [target], confirmed: false));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => test.DeleteAsync([Guid.NewGuid()], [target]));
        test.Db.ChangeTracker.Clear();
        Assert.Equal(4, await test.Db.FileEntries.CountAsync());
        await test.DeleteAsync([], [target]);
        Assert.Empty(await test.Db.FileFolders.ToListAsync());
        Assert.Empty(await test.Db.FileEntries.ToListAsync());
        Assert.Empty(await test.Db.FileShares.ToListAsync());
        Assert.Contains("FileDeleted", await test.ActionsAsync(nested.FileEntryId));
        Assert.Contains("FolderDeleted", await test.ActionsAsync(child));
    }

    /// <summary>Prüft mehrere Gruppen, Vererbung über Ebenen, Herkunft und ungültige Gruppen.</summary>
    [Fact]
    public async Task GroupSharesInheritFromFoldersAndRejectUnknownGroups()
    {
        await using var test = await TestContext.CreateAsync();
        var board = await test.AddGroupAsync("Vorstand");
        var team = await test.AddGroupAsync("Tennis");
        var inactive = await test.AddGroupAsync("Ruhend", isActive: false);
        var outer = await test.AddFolderAsync("Außen");
        var inner = await test.AddFolderAsync("Innen", outer);
        await test.ShareFolderAsync(outer, board);
        var file = await test.UploadAsync("plan.pdf", inner);
        Assert.Equal(["Vorstand"], file.Groups.Select(group => group.Name));

        await Assert.ThrowsAsync<ArgumentException>(() => test.ShareFileAsync(file.FileEntryId, Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(() => test.ShareFileAsync(file.FileEntryId, inactive));
        var shares = await test.ShareFileAsync(file.FileEntryId, team, board);
        Assert.Equal(["Tennis", "Vorstand"], shares.Own.Select(group => group.Name));
        Assert.Equal("Außen", Assert.Single(shares.Inherited).FolderName);
        Assert.DoesNotContain(shares.Available, group => group.GroupId == inactive);

        await test.ShareFileAsync(file.FileEntryId, team);
        await test.MoveAsync([file.FileEntryId], [], null);
        Assert.Equal(["Tennis"], (await test.ListAsync()).Files.Single().Groups.Select(group => group.Name));
        Assert.Empty((await test.ShareFileAsync(file.FileEntryId)).Own);
        Assert.Contains("FileShared", await test.ActionsAsync(file.FileEntryId));
        Assert.Contains("FileShareRevoked", await test.ActionsAsync(file.FileEntryId));
        Assert.Single(await test.Db.FileEntries.ToListAsync());
    }

    /// <summary>Prüft den Mitgliederzugriff über Vererbung, Gruppenende, Deaktivierung, Ablauf und verborgene Ordnernamen.</summary>
    [Fact]
    public async Task MembersSeeOnlyCurrentSharedFiles()
    {
        await using var test = await TestContext.CreateAsync();
        var board = await test.AddGroupAsync("Vorstand");
        var other = await test.AddGroupAsync("Tennis");
        var accountId = await test.AddMemberAsync(board);
        var secret = await test.AddFolderAsync("Geheim");
        var shared = await test.AddFolderAsync("Freigegeben", secret);
        var deep = await test.AddFolderAsync("Tiefer", shared);
        await test.ShareFolderAsync(shared, board);
        var plan = await test.UploadAsync("plan.pdf", deep, expiresOn: test.Today);
        var single = await test.UploadAsync("einzeln.pdf", secret);
        await test.ShareFileAsync(single.FileEntryId, board);
        var hidden = await test.UploadAsync("verborgen.pdf", secret);
        await test.ShareFileAsync(hidden.FileEntryId, other);
        var service = new MemberFileService(test.Db, test.Contents);

        var root = await service.GetFilesAsync(accountId, null, null, default);
        Assert.Equal(["Freigegeben"], root.Folders.Select(folder => folder.Name));
        Assert.Equal(["einzeln.pdf"], root.Files.Select(file => file.Name));
        Assert.Equal(["Tiefer"], (await service.GetFilesAsync(accountId, shared, null, default)).Folders.Select(folder => folder.Name));
        Assert.Equal(["plan.pdf"], (await service.GetFilesAsync(accountId, deep, null, default)).Files.Select(file => file.Name));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetFilesAsync(accountId, secret, null, default));
        var search = await service.GetFilesAsync(accountId, null, "e", default);
        Assert.Equal(["Freigegeben", "Tiefer"], search.Folders.Select(folder => folder.Name));
        Assert.Equal(["einzeln.pdf"], search.Files.Select(file => file.Name));
        Assert.NotNull(await service.GetDownloadAsync(accountId, plan.FileEntryId, default));
        Assert.Null(await service.GetDownloadAsync(accountId, hidden.FileEntryId, default));

        await test.Db.FileEntries.Where(file => file.FileEntryId == plan.FileEntryId)
            .ExecuteUpdateAsync(update => update.SetProperty(file => file.ExpiresOn, test.Today.AddDays(-1)));
        Assert.Null(await service.GetDownloadAsync(accountId, plan.FileEntryId, default));
        Assert.Empty((await service.GetFilesAsync(accountId, deep, null, default)).Files);

        await test.Db.Groups.Where(group => group.GroupId == board)
            .ExecuteUpdateAsync(update => update.SetProperty(group => group.IsActive, false));
        Assert.Empty((await service.GetFilesAsync(accountId, null, null, default)).Files);
        await test.Db.Groups.Where(group => group.GroupId == board)
            .ExecuteUpdateAsync(update => update.SetProperty(group => group.IsActive, true));
        Assert.NotNull(await service.GetDownloadAsync(accountId, single.FileEntryId, default));
        await test.Db.GroupAssignments.ExecuteUpdateAsync(update => update.SetProperty(item => item.ValidUntil, test.Today.AddDays(-1)));
        Assert.Null(await service.GetDownloadAsync(accountId, single.FileEntryId, default));
    }

    /// <summary>Prüft Setzen, Ablehnen, Filtern, Verlängern und Entfernen des Ablaufdatums für die Verwaltung.</summary>
    [Fact]
    public async Task ExpiryIsValidatedFilteredAndExtendable()
    {
        await using var test = await TestContext.CreateAsync();
        var folder = await test.AddFolderAsync("Pläne");
        await Assert.ThrowsAsync<ArgumentException>(() => test.UploadAsync("alt.pdf", expiresOn: test.Today.AddDays(-1)));
        var file = await test.UploadAsync("plan.pdf", folder);
        Assert.Null(file.ExpiresOn);
        await Assert.ThrowsAsync<ArgumentException>(() => test.SetExpiryAsync(test.Today.AddDays(-1), file.FileEntryId));
        await test.SetExpiryAsync(test.Today, file.FileEntryId);
        Assert.False((await test.ListAsync(folder)).Files.Single().IsExpired);
        await test.Db.FileEntries.ExecuteUpdateAsync(update => update.SetProperty(item => item.ExpiresOn, test.Today.AddDays(-1)));
        test.Db.ChangeTracker.Clear();
        var expired = (await test.Files.GetFilesAsync(test.OrganizationId, null, null, true, default)).Files.Single();
        Assert.True(expired.IsExpired);
        Assert.Equal("Dateien / Pläne", expired.Location);
        Assert.NotNull(await test.Files.GetDownloadAsync(test.OrganizationId, file.FileEntryId, default));
        var renamed = await test.Files.UpdateFileAsync(test.OrganizationId, test.ActorId, file.FileEntryId,
            new UpdateFileRequest { Name = "plan-alt.pdf" }, default);
        Assert.True(renamed.IsExpired);
        await test.SetExpiryAsync(null, file.FileEntryId);
        Assert.Empty((await test.Files.GetFilesAsync(test.OrganizationId, null, null, true, default)).Files);
        Assert.Contains("FileExpiryChanged", await test.ActionsAsync(file.FileEntryId));
    }

    /// <summary>Prüft Bestätigung, Unabhängigkeit von Gruppen, Ablauf, Deaktivierung und neue Adresse öffentlicher Links.</summary>
    [Fact]
    public async Task PublicLinksRequireConfirmationHonorExpiryAndRotate()
    {
        await using var test = await TestContext.CreateAsync();
        var file = await test.UploadAsync("satzung.pdf");
        Assert.Null(file.PublicUrl);
        Assert.Null(await test.Files.GetPublicDownloadAsync(file.FileEntryId.ToString(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => test.LinkAsync(file.FileEntryId, confirmed: false));
        var url = (await test.LinkAsync(file.FileEntryId)).PublicUrl!;
        Assert.Equal(url, (await test.LinkAsync(file.FileEntryId)).PublicUrl);
        var token = url.Split('/')[4];
        Assert.Equal(48, token.Length);
        Assert.NotNull(await test.Files.GetPublicDownloadAsync(token, default));

        var folder = await test.AddFolderAsync("Recht");
        await test.MoveAsync([file.FileEntryId], [], folder);
        await test.UploadAsync("satzung.pdf", folder, content: "Neu", conflict: "replace");
        Assert.Equal("Neu"u8.ToArray(), await ReadAllAsync(await test.Files.GetPublicDownloadAsync(token, default)));
        await test.Db.FileEntries.ExecuteUpdateAsync(update => update.SetProperty(item => item.ExpiresOn, test.Today.AddDays(-1)));
        test.Db.ChangeTracker.Clear();
        Assert.Null(await test.Files.GetPublicDownloadAsync(token, default));
        await test.SetExpiryAsync(test.Today, file.FileEntryId);
        Assert.NotNull(await test.Files.GetPublicDownloadAsync(token, default));

        await test.Files.RevokePublicLinkAsync(test.OrganizationId, test.ActorId, file.FileEntryId, default);
        Assert.Null(await test.Files.GetPublicDownloadAsync(token, default));
        Assert.NotEqual(url, (await test.LinkAsync(file.FileEntryId)).PublicUrl);
        Assert.Contains("FilePublicLinkRevoked", await test.ActionsAsync(file.FileEntryId));
        Assert.DoesNotContain(await test.Db.AuditEntries.ToListAsync(), entry => entry.ChangeSummary?.Contains(token) == true);
    }

    /// <summary>Prüft Bestätigung, Ordnerstruktur, bereinigte Namen und vollständige Ablehnung des Sammeldownloads.</summary>
    [Fact]
    public async Task BatchDownloadKeepsFolderStructure()
    {
        await using var test = await TestContext.CreateAsync();
        var outer = await test.AddFolderAsync("..");
        var inner = await test.AddFolderAsync("Innen", outer);
        var nested = await test.UploadAsync("a/b.txt", inner);
        var file = await test.UploadAsync("eins.txt");
        await test.UploadAsync("nicht-gewählt.txt");
        var selection = new FileSelectionRequest
        {
            FileEntryIds = [file.FileEntryId, nested.FileEntryId], FileFolderIds = [outer, inner], Confirmed = true
        };
        await Assert.ThrowsAsync<ArgumentException>(() => test.Files.CreateBatchDownloadAsync(test.OrganizationId,
            new FileSelectionRequest { FileEntryIds = [file.FileEntryId] }, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => test.Files.CreateBatchDownloadAsync(test.OrganizationId,
            new FileSelectionRequest { FileEntryIds = [file.FileEntryId, Guid.NewGuid()], Confirmed = true }, default));
        var archive = await test.Files.CreateBatchDownloadAsync(test.OrganizationId, selection, default);
        await using var content = archive.Content;
        using var zip = new ZipArchive(content, ZipArchiveMode.Read);
        Assert.Equal(["_/", "_/Innen/", "_/Innen/a_b.txt", "eins.txt"], zip.Entries.Select(entry => entry.FullName));
        using var reader = new StreamReader(zip.GetEntry("eins.txt")!.Open());
        Assert.Equal("Inhalt", await reader.ReadToEndAsync());
    }

    /// <summary>Verhindert Lesen und Ändern über Organisationsgrenzen hinweg.</summary>
    [Fact]
    public async Task ForeignOrganizationsCannotAccessFiles()
    {
        await using var test = await TestContext.CreateAsync();
        var folder = await test.AddFolderAsync("Intern");
        var file = await test.UploadAsync("intern.pdf", folder);
        var foreignId = Guid.NewGuid();
        test.Db.Organizations.Add(new Organization { OrganizationId = foreignId, Name = "Fremd", CreatedAt = DateTimeOffset.UtcNow });
        await test.Db.SaveChangesAsync();
        Assert.Null(await test.Files.GetDownloadAsync(foreignId, file.FileEntryId, default));
        Assert.Empty((await test.Files.GetFilesAsync(foreignId, null, "intern", false, default)).Files);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => test.Files.GetFilesAsync(foreignId, folder, null, false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => test.Files.DeleteAsync(foreignId, test.ActorId,
            new FileSelectionRequest { FileFolderIds = [folder], Confirmed = true }, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => test.Files.SetFileSharesAsync(foreignId, test.ActorId,
            file.FileEntryId, new FileSharesRequest { GroupIds = [] }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => test.Files.CreateFolderAsync(foreignId, test.ActorId,
            new FileFolderRequest { Name = "Neu", ParentFolderId = folder }, default));
    }

    /// <summary>Prüft, dass neue Inhalte außerhalb der Datenbank liegen, Prüfsumme und Größe stimmen und ersetzte oder gelöschte Dateien entfernt werden.</summary>
    [Fact]
    public async Task ContentIsStoredOutsideTheDatabaseAndRemovedWithTheFile()
    {
        await using var test = await TestContext.CreateAsync();
        var file = await test.UploadAsync("bericht.txt", content: "Alt");
        var stored = await test.Db.FileEntries.AsNoTracking().SingleAsync();
        Assert.Null(stored.Content);
        Assert.Equal(3, stored.SizeBytes);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData("Alt"u8)), stored.ContentSha256);
        var oldPath = PathOf(test, stored.StorageKey);
        Assert.True(File.Exists(oldPath));
        Assert.Equal("Alt", Encoding.UTF8.GetString(await ReadAllAsync(await test.Files.GetDownloadAsync(test.OrganizationId, file.FileEntryId, default))));

        await test.UploadAsync("bericht.txt", content: "Neu", conflict: "replace");
        Assert.False(File.Exists(oldPath));
        var replaced = await test.Db.FileEntries.AsNoTracking().SingleAsync();
        var newPath = PathOf(test, replaced.StorageKey);
        Assert.True(File.Exists(newPath));
        Assert.Equal("Neu", Encoding.UTF8.GetString(await ReadAllAsync(await test.Files.GetDownloadAsync(test.OrganizationId, file.FileEntryId, default))));

        await test.DeleteAsync([file.FileEntryId], []);
        Assert.False(File.Exists(newPath));
    }

    /// <summary>Prüft, dass ein zu großer Upload keine Datei hinterlässt und ungültige Speicherschlüssel abgelehnt werden.</summary>
    [Fact]
    public async Task OversizedUploadsLeaveNoFileBehind()
    {
        await using var test = await TestContext.CreateAsync(maxFileSizeBytes: 4);
        await Assert.ThrowsAsync<ArgumentException>(() => test.UploadAsync("gross.txt", content: "Fünf!"));
        var leftovers = Directory.Exists(test.StorageDirectory) ? Directory.GetFiles(test.StorageDirectory, "*", SearchOption.AllDirectories) : [];
        Assert.Empty(leftovers);
        Assert.Empty(await test.Db.FileEntries.ToListAsync());
        Assert.Throws<ArgumentException>(() => test.Contents.Delete("../etc"));
    }

    /// <summary>Prüft, dass vor der Dateiablage in der Datenbank gespeicherte Inhalte lesbar bleiben und durch Ersetzen in die Ablage wechseln.</summary>
    [Fact]
    public async Task LegacyContentInDatabaseRemainsDownloadableAndMovesOnReplace()
    {
        await using var test = await TestContext.CreateAsync();
        var fileId = Guid.NewGuid();
        test.Db.FileEntries.Add(new FileEntry
        {
            FileEntryId = fileId, OrganizationId = test.OrganizationId, Name = "alt.txt", StorageKey = Guid.NewGuid().ToString("N"),
            MimeType = "text/plain", SizeBytes = 5, Content = "Altbe"u8.ToArray(), UploadedBy = test.ActorId,
            CreatedAt = DateTimeOffset.UtcNow, ModifiedAt = DateTimeOffset.UtcNow
        });
        await test.Db.SaveChangesAsync();
        Assert.Equal("Altbe", Encoding.UTF8.GetString(await ReadAllAsync(await test.Files.GetDownloadAsync(test.OrganizationId, fileId, default))));

        await test.UploadAsync("alt.txt", content: "Neu", conflict: "replace");
        var replaced = await test.Db.FileEntries.AsNoTracking().SingleAsync();
        Assert.Null(replaced.Content);
        Assert.NotNull(replaced.ContentSha256);
        Assert.Equal("Neu", Encoding.UTF8.GetString(await ReadAllAsync(await test.Files.GetDownloadAsync(test.OrganizationId, fileId, default))));
    }

    /// <summary>Liefert den Dateipfad eines Speicherschlüssels im Testverzeichnis.</summary>
    private static string PathOf(TestContext test, string storageKey) =>
        Path.Combine(test.StorageDirectory, storageKey[..2], storageKey);

    /// <summary>Liest den vollständigen Inhalt eines Downloads und schließt den Stream.</summary>
    private static async Task<byte[]> ReadAllAsync(FileDownloadContent? download)
    {
        await using var content = download!.Content;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    /// <summary>Stellt eine isolierte SQLite-Datenbank mit Organisation, Konto und Kurzbefehlen bereit.</summary>
    private sealed class TestContext : IAsyncDisposable
    {
        private readonly SqliteConnection connection;

        /// <summary>Verbindet Datenbank und Dienste mit einer geöffneten Verbindung und einem eigenen Dateiablage-Ordner.</summary>
        private TestContext(SqliteConnection connection, long maxFileSizeBytes)
        {
            this.connection = connection;
            Db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
            Contents = new FileContentStore(StorageDirectory);
            Files = new FileService(Db, Contents, maxFileSizeBytes);
        }

        public WeVereinDbContext Db { get; }
        public FileService Files { get; }
        public FileContentStore Contents { get; }
        public string StorageDirectory { get; } = Path.Combine(Path.GetTempPath(), "weverein-tests", Guid.NewGuid().ToString("N"));
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public Guid ActorId { get; } = Guid.NewGuid();
        public DateOnly Today { get; } = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).DateTime);

        /// <summary>Erstellt das aktuelle Schema mit einer Organisation und einem Administrationskonto.</summary>
        public static async Task<TestContext> CreateAsync(long maxFileSizeBytes = FileService.DefaultMaximumFileSizeBytes)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var test = new TestContext(connection, maxFileSizeBytes);
            await test.Db.Database.EnsureCreatedAsync();
            test.Db.Organizations.Add(new Organization
            {
                OrganizationId = test.OrganizationId, Name = "Testverein", TimeZone = "Europe/Berlin", CreatedAt = DateTimeOffset.UtcNow
            });
            test.Db.Users.Add(new Administrator
            {
                Id = test.ActorId, OrganizationId = test.OrganizationId, UserName = "ada@example.invalid",
                FirstName = "Ada", LastName = "Lovelace", Status = "Active"
            });
            await test.Db.SaveChangesAsync();
            return test;
        }

        /// <summary>Legt eine Gruppe an und liefert ihre Kennung.</summary>
        public async Task<Guid> AddGroupAsync(string name, bool isActive = true)
        {
            var group = new Group { GroupId = Guid.NewGuid(), OrganizationId = OrganizationId, Name = name, IsActive = isActive };
            Db.Groups.Add(group);
            await Db.SaveChangesAsync();
            return group.GroupId;
        }

        /// <summary>Legt ein Mitglied mit Zugang und Gruppenzuordnung an und liefert die Kontokennung.</summary>
        public async Task<Guid> AddMemberAsync(Guid groupId)
        {
            var member = new Member { MemberId = Guid.NewGuid(), OrganizationId = OrganizationId, MemberType = "Person", Status = "Active" };
            var account = new MemberAccount
            {
                MemberAccountId = Guid.NewGuid(), OrganizationId = OrganizationId, MemberId = member.MemberId,
                Email = "mitglied@example.invalid", NormalizedEmail = "MITGLIED@EXAMPLE.INVALID", VerifiedAt = DateTimeOffset.UtcNow
            };
            Db.AddRange(member, account, new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = OrganizationId, GroupId = groupId, MemberId = member.MemberId
            });
            await Db.SaveChangesAsync();
            return account.MemberAccountId;
        }

        /// <summary>Legt einen Ordner an und liefert seine Kennung.</summary>
        public async Task<Guid> AddFolderAsync(string name, Guid? parentId = null) =>
            (await Files.CreateFolderAsync(OrganizationId, ActorId,
                new FileFolderRequest { Name = name, ParentFolderId = parentId }, default)).FileFolderId;

        /// <summary>Lädt eine Textdatei mit den angegebenen Optionen hoch.</summary>
        public Task<FileEntryResponse> UploadAsync(
            string name, Guid? folderId = null, string content = "Inhalt", DateOnly? expiresOn = null, string? conflict = null)
        {
            var bytes = Encoding.UTF8.GetBytes(content);
            return Files.UploadFileAsync(OrganizationId, ActorId, new FileUploadRequest
            {
                File = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "File", name) { Headers = new HeaderDictionary() },
                FolderId = folderId, ExpiresOn = expiresOn, Conflict = conflict
            }, new MemoryStream(bytes), default);
        }

        /// <summary>Lädt den Inhalt eines Ordners.</summary>
        public Task<FileListResponse> ListAsync(Guid? folderId = null) =>
            Files.GetFilesAsync(OrganizationId, folderId, null, false, default);

        /// <summary>Verschiebt Dateien und Ordner gemeinsam.</summary>
        public Task MoveAsync(Guid[] files, Guid[] folders, Guid? target) => Files.MoveAsync(OrganizationId, ActorId,
            new FileMoveRequest { FileEntryIds = files, FileFolderIds = folders, TargetFolderId = target }, default);

        /// <summary>Löscht Dateien und Ordner gemeinsam.</summary>
        public Task DeleteAsync(Guid[] files, Guid[] folders, bool confirmed = true) => Files.DeleteAsync(OrganizationId, ActorId,
            new FileSelectionRequest { FileEntryIds = files, FileFolderIds = folders, Confirmed = confirmed }, default);

        /// <summary>Setzt das Ablaufdatum einer Datei.</summary>
        public Task SetExpiryAsync(DateOnly? date, Guid fileId) => Files.SetExpiryAsync(OrganizationId, ActorId,
            new FileExpiryRequest { FileEntryIds = [fileId], ExpiresOn = date }, default);

        /// <summary>Setzt die eigenen Freigaben einer Datei.</summary>
        public Task<FileSharesResponse> ShareFileAsync(Guid fileId, params Guid[] groups) => Files.SetFileSharesAsync(
            OrganizationId, ActorId, fileId, new FileSharesRequest { GroupIds = groups }, default);

        /// <summary>Setzt die eigenen Freigaben eines Ordners.</summary>
        public Task<FileSharesResponse> ShareFolderAsync(Guid folderId, params Guid[] groups) => Files.SetFolderSharesAsync(
            OrganizationId, ActorId, folderId, new FileSharesRequest { GroupIds = groups }, default);

        /// <summary>Erstellt einen öffentlichen Link.</summary>
        public Task<FileEntryResponse> LinkAsync(Guid fileId, bool confirmed = true) =>
            Files.CreatePublicLinkAsync(OrganizationId, ActorId, fileId, confirmed, default);

        /// <summary>Liest die protokollierten Aktionen eines Eintrags.</summary>
        public Task<List<string>> ActionsAsync(Guid entityId) =>
            Db.AuditEntries.Where(entry => entry.EntityId == entityId).Select(entry => entry.Action).ToListAsync();

        /// <summary>Gibt Datenbank und Verbindung frei.</summary>
        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
            try
            {
                if (Directory.Exists(StorageDirectory)) Directory.Delete(StorageDirectory, recursive: true);
            }
            catch (IOException)
            {
                // Temporäre Testdateien werden vom Betriebssystem spätestens beim Beenden des Testlaufs aufgeräumt.
            }
        }
    }
}
