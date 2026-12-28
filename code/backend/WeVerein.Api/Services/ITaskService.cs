using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Aufgaben, Zuständigkeiten, Statuswechsel und Kommentare je Organisation.</summary>
public interface ITaskService
{
    /// <summary>Liefert die für das Konto sichtbaren Aufgaben gefiltert und seitenweise.</summary>
    Task<TaskListResponse> GetTasksAsync(
        Guid organizationId, Guid administratorId, TaskQuery query, CancellationToken cancellationToken);

    /// <summary>Liefert eine einzelne sichtbare Aufgabe samt Kommentaren.</summary>
    Task<TaskResponse?> GetTaskAsync(
        Guid organizationId, Guid administratorId, Guid taskId, CancellationToken cancellationToken);

    /// <summary>Liefert zuweisbare Konten und zugängliche Gruppen für die Aufgabenpflege.</summary>
    Task<TaskOptionsResponse> GetOptionsAsync(
        Guid organizationId, Guid administratorId, CancellationToken cancellationToken);

    /// <summary>Legt eine Aufgabe nach serverseitiger Prüfung an und protokolliert sie.</summary>
    Task<TaskResponse> CreateTaskAsync(
        Guid organizationId, Guid actorId, TaskRequest request, CancellationToken cancellationToken);

    /// <summary>Aktualisiert eine sichtbare Aufgabe und protokolliert Status- und Zuweisungsänderungen.</summary>
    Task<TaskResponse?> UpdateTaskAsync(
        Guid organizationId, Guid actorId, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken);

    /// <summary>Löscht eine erledigte oder abgebrochene sichtbare Aufgabe samt Kommentaren nach Bestätigung.</summary>
    Task<bool> DeleteTaskAsync(
        Guid organizationId, Guid actorId, Guid taskId, bool confirmed, CancellationToken cancellationToken);

    /// <summary>Liefert die Kommentare einer sichtbaren Aufgabe chronologisch.</summary>
    Task<IReadOnlyList<TaskCommentResponse>?> GetCommentsAsync(
        Guid organizationId, Guid administratorId, Guid taskId, CancellationToken cancellationToken);

    /// <summary>Speichert einen neuen Kommentar mit verfassendem Konto und Zeitpunkt.</summary>
    Task<TaskCommentResponse?> AddCommentAsync(
        Guid organizationId, Guid actorId, Guid taskId, TaskCommentRequest request, CancellationToken cancellationToken);
}
