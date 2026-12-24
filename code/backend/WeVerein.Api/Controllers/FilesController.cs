using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet Dateien, Ordner, Gruppenfreigaben und öffentliche Links der angemeldeten Organisation.</summary>
[ApiController]
[Authorize(Policy = "FilesRead")]
[Route("api/files")]
public sealed class FilesController(IFileService files) : ControllerBase
{
    private const long MaximumUploadRequestBytes = 64L * 1024 * 1024;

    /// <summary>Liefert den Inhalt eines Ordners oder Such- und Ablauftreffer über alle Ebenen.</summary>
    [HttpGet]
    public Task<IActionResult> GetFiles(
        [FromQuery] Guid? folderId, [FromQuery] string? search, [FromQuery] bool expired, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, _) =>
            Ok(await files.GetFilesAsync(organizationId, folderId, search, expired, cancellationToken)));

    /// <summary>Liefert den Ordnerbaum für Zielauswahl und Löschbestätigung.</summary>
    [HttpGet("folders")]
    public Task<IActionResult> GetFolders(CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, _) => Ok(await files.GetFoldersAsync(organizationId, cancellationToken)));

    /// <summary>Legt einen Ordner auf der obersten Ebene oder in einem anderen Ordner an.</summary>
    [HttpPost("folders")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> CreateFolder(FileFolderRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) => StatusCode(StatusCodes.Status201Created,
            await files.CreateFolderAsync(organizationId, actorId, request, cancellationToken)));

    /// <summary>Benennt einen Ordner um oder verschiebt ihn.</summary>
    [HttpPatch("folders/{folderId:guid}")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> UpdateFolder(Guid folderId, UpdateFolderRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
            Ok(await files.UpdateFolderAsync(organizationId, actorId, folderId, request, cancellationToken)));

    /// <summary>Löscht einen Ordner nach Bestätigung samt Inhalt.</summary>
    [HttpDelete("folders/{folderId:guid}")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> DeleteFolder(
        Guid folderId, [FromQuery] bool confirmed, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
        {
            await files.DeleteAsync(organizationId, actorId,
                new FileSelectionRequest { FileFolderIds = [folderId], Confirmed = confirmed }, cancellationToken);
            return NoContent();
        });

    /// <summary>Lädt eine Datei in einen Ordner oder auf die oberste Ebene hoch.</summary>
    [HttpPost]
    [Authorize(Policy = "FilesWrite")]
    [RequestSizeLimit(MaximumUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumUploadRequestBytes)]
    public Task<IActionResult> Upload([FromForm] FileUploadRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
        {
            if (request.File is null) throw new ArgumentException("Wählen Sie eine Datei aus.");
            if (request.File.Length > files.MaxFileSizeBytes)
                throw new ArgumentException($"Die Datei überschreitet die maximale Größe von {files.MaxFileSizeBytes / 1048576d:0.##} MiB.");
            await using var stream = new MemoryStream((int)request.File.Length);
            await request.File.CopyToAsync(stream, cancellationToken);
            return StatusCode(StatusCodes.Status201Created,
                await files.UploadFileAsync(organizationId, actorId, request, stream.ToArray(), cancellationToken));
        });

    /// <summary>Lädt eine Datei herunter oder zeigt unterstützte Typen mit <c>view=true</c> im Browser an.</summary>
    [HttpGet("{fileEntryId:guid}/download")]
    public Task<IActionResult> Download(Guid fileEntryId, [FromQuery] bool view, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, _) => FileDelivery.Create(this,
            await files.GetDownloadAsync(organizationId, fileEntryId, cancellationToken), view));

    /// <summary>Ändert Name, Ordner oder Ablaufdatum einer Datei.</summary>
    [HttpPatch("{fileEntryId:guid}")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> UpdateFile(Guid fileEntryId, UpdateFileRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
            Ok(await files.UpdateFileAsync(organizationId, actorId, fileEntryId, request, cancellationToken)));

    /// <summary>Löscht eine Datei nach Bestätigung samt Freigaben und öffentlichem Link.</summary>
    [HttpDelete("{fileEntryId:guid}")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> DeleteFile(
        Guid fileEntryId, [FromQuery] bool confirmed, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
        {
            await files.DeleteAsync(organizationId, actorId,
                new FileSelectionRequest { FileEntryIds = [fileEntryId], Confirmed = confirmed }, cancellationToken);
            return NoContent();
        });

    /// <summary>Verschiebt ausgewählte Dateien und Ordner gemeinsam.</summary>
    [HttpPost("batch-move")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> BatchMove(FileMoveRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
        {
            await files.MoveAsync(organizationId, actorId, request, cancellationToken);
            return NoContent();
        });

    /// <summary>Löscht ausgewählte Dateien und Ordner nach Bestätigung gemeinsam.</summary>
    [HttpPost("batch-delete")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> BatchDelete(FileSelectionRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
        {
            await files.DeleteAsync(organizationId, actorId, request, cancellationToken);
            return NoContent();
        });

    /// <summary>Setzt oder entfernt das Ablaufdatum ausgewählter Dateien.</summary>
    [HttpPost("batch-expiry")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> BatchExpiry(FileExpiryRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
        {
            await files.SetExpiryAsync(organizationId, actorId, request, cancellationToken);
            return NoContent();
        });

    /// <summary>Erzeugt nach Bestätigung ein Archiv aus ausgewählten Dateien und Ordnern.</summary>
    [HttpPost("batch-download")]
    public Task<IActionResult> BatchDownload(FileSelectionRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, _) =>
        {
            var archive = await files.CreateBatchDownloadAsync(organizationId, request, cancellationToken);
            return File(archive.Content, archive.MimeType, archive.FileName);
        });

    /// <summary>Liefert eigene und geerbte Freigaben einer Datei.</summary>
    [HttpGet("{fileEntryId:guid}/shares")]
    public Task<IActionResult> GetFileShares(Guid fileEntryId, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, _) =>
            Ok(await files.GetFileSharesAsync(organizationId, fileEntryId, cancellationToken)));

    /// <summary>Setzt die eigenen Freigaben einer Datei.</summary>
    [HttpPut("{fileEntryId:guid}/shares")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> SetFileShares(Guid fileEntryId, FileSharesRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
            Ok(await files.SetFileSharesAsync(organizationId, actorId, fileEntryId, request, cancellationToken)));

    /// <summary>Liefert eigene und geerbte Freigaben eines Ordners.</summary>
    [HttpGet("folders/{folderId:guid}/shares")]
    public Task<IActionResult> GetFolderShares(Guid folderId, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, _) =>
            Ok(await files.GetFolderSharesAsync(organizationId, folderId, cancellationToken)));

    /// <summary>Setzt die eigenen Freigaben eines Ordners.</summary>
    [HttpPut("folders/{folderId:guid}/shares")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> SetFolderShares(Guid folderId, FileSharesRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
            Ok(await files.SetFolderSharesAsync(organizationId, actorId, folderId, request, cancellationToken)));

    /// <summary>Erstellt nach Bestätigung einen öffentlichen Link für eine Datei.</summary>
    [HttpPost("{fileEntryId:guid}/public-link")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> CreatePublicLink(Guid fileEntryId, PublicLinkRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
            Ok(await files.CreatePublicLinkAsync(organizationId, actorId, fileEntryId, request.Confirmed, cancellationToken)));

    /// <summary>Deaktiviert den öffentlichen Link einer Datei.</summary>
    [HttpDelete("{fileEntryId:guid}/public-link")]
    [Authorize(Policy = "FilesWrite")]
    public Task<IActionResult> RevokePublicLink(Guid fileEntryId, CancellationToken cancellationToken) =>
        RunAsync(async (organizationId, actorId) =>
        {
            await files.RevokePublicLinkAsync(organizationId, actorId, fileEntryId, cancellationToken);
            return NoContent();
        });

    /// <summary>Ermittelt Organisation und Konto und übersetzt fachliche Fehler in einheitliche HTTP-Antworten.</summary>
    private async Task<IActionResult> RunAsync(Func<Guid, Guid, Task<IActionResult>> action)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return await action(organizationId, actorId);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("request", exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }
}

/// <summary>Stellt Dateien über ihren öffentlichen Link ohne Anmeldung bereit.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/files")]
public sealed class PublicFilesController(IFileService files) : ControllerBase
{
    /// <summary>Liefert die verlinkte Datei, solange der Link aktiv und die Datei nicht abgelaufen ist.</summary>
    [HttpGet("{token}/download")]
    public async Task<IActionResult> Download(string token, CancellationToken cancellationToken)
    {
        Response.Headers["X-Robots-Tag"] = "noindex";
        return FileDelivery.Create(this, await files.GetPublicDownloadAsync(token, cancellationToken), view: true);
    }
}

/// <summary>Stellt Mitgliedern freigegebene Vereinsdateien schreibgeschützt bereit.</summary>
[ApiController]
[Authorize(Policy = "MemberPortal")]
[Route("api/member-access/files")]
public sealed class MemberFilesController(IMemberFileService files) : ControllerBase
{
    /// <summary>Listet oder durchsucht die für das Mitglied zugänglichen Ordner und Dateien.</summary>
    [HttpGet]
    public async Task<ActionResult<MemberFileListResponse>> List(
        [FromQuery] Guid? folderId, [FromQuery] string? search, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await files.GetFilesAsync(accountId, folderId, search, cancellationToken)); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    /// <summary>Liefert eine zugängliche Datei; HEAD prüft die Verfügbarkeit vor dem Öffnen.</summary>
    [HttpGet("{fileEntryId:guid}/download")]
    [HttpHead("{fileEntryId:guid}/download")]
    public async Task<IActionResult> Download(Guid fileEntryId, [FromQuery] bool view, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId)) return Forbid();
        try { return FileDelivery.Create(this, await files.GetDownloadAsync(accountId, fileEntryId, cancellationToken), view); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
}

/// <summary>Liefert Dateiinhalte einheitlich als sichere Ansicht oder als Download aus.</summary>
internal static class FileDelivery
{
    private static readonly HashSet<string> ViewableTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf", "image/png", "image/jpeg", "image/gif", "image/webp"
    };

    /// <summary>Zeigt nur unbedenkliche Dateitypen im Browser an und erzwingt für alle übrigen den Download.</summary>
    public static IActionResult Create(ControllerBase controller, FileDownloadContent? file, bool view)
    {
        var headers = controller.Response.Headers;
        headers.CacheControl = "no-store";
        headers.XContentTypeOptions = "nosniff";
        if (file is null) return controller.NotFound();
        var mimeType = MediaTypeHeaderValue.TryParse(file.MimeType, out var parsed) ? parsed.MediaType.ToString() : "";
        if (mimeType.Length == 0) mimeType = "application/octet-stream";
        if (!view || !ViewableTypes.Contains(mimeType)) return controller.File(file.Content, mimeType, file.Name);
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(file.Name);
        headers.ContentDisposition = disposition.ToString();
        return controller.File(file.Content, mimeType);
    }
}
