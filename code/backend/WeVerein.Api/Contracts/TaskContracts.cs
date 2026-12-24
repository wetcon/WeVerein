namespace WeVerein.Api.Contracts;

/// <summary>Enthält die Felder einer neuen Aufgabe einschließlich optionaler Zuständigkeiten und Gruppe.</summary>
public sealed class TaskRequest
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? Status { get; init; }
    public DateOnly? DueAt { get; init; }
    public IReadOnlyList<Guid>? AssigneeIds { get; init; }
    public Guid? GroupId { get; init; }
}

/// <summary>Beschreibt teilweise Änderungen an einer Aufgabe und das gezielte Leeren optionaler Felder.</summary>
public sealed class UpdateTaskRequest
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? Status { get; init; }
    public DateOnly? DueAt { get; init; }
    public bool ClearDueAt { get; init; }
    public IReadOnlyList<Guid>? AssigneeIds { get; init; }
    public Guid? GroupId { get; init; }
    public bool ClearGroupId { get; init; }
}

/// <summary>Schränkt die Aufgabenliste nach Status, Zuständigkeit, Fälligkeit und Gruppe ein.</summary>
public sealed class TaskQuery
{
    public string? Status { get; init; }
    public Guid? AssigneeId { get; init; }
    public bool Unassigned { get; init; }
    public DateOnly? DueFrom { get; init; }
    public DateOnly? DueTo { get; init; }
    public Guid? GroupId { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

/// <summary>Legt den Text eines neuen Aufgabenkommentars fest.</summary>
public sealed class TaskCommentRequest
{
    public string? Body { get; init; }
}

/// <summary>Beschreibt ein zuweisbares Administrationskonto für die Auswahl.</summary>
public sealed record TaskAssigneeOption(Guid AdministratorId, string Name, string Email);

/// <summary>Stellt zuweisbare Konten und für das aktuelle Konto zugängliche Gruppen bereit.</summary>
public sealed record TaskOptionsResponse(
    IReadOnlyList<TaskAssigneeOption> Assignees,
    IReadOnlyList<GroupOptionResponse> Groups);

/// <summary>Beschreibt einen Aufgabenkommentar samt verfassendem Konto.</summary>
public sealed record TaskCommentResponse(
    Guid TaskCommentId,
    Guid TaskId,
    Guid AuthorId,
    string AuthorName,
    string Body,
    DateTimeOffset CreatedAt);

/// <summary>Enthält eine Aufgabe mit Zuständigkeiten, Gruppenname und chronologischen Kommentaren.</summary>
public sealed record TaskResponse(
    Guid TaskId,
    string Title,
    string? Description,
    string Status,
    DateOnly? DueAt,
    Guid CreatedBy,
    IReadOnlyList<Guid> AssigneeIds,
    IReadOnlyList<string> AssigneeNames,
    Guid? GroupId,
    string? GroupName,
    IReadOnlyList<TaskCommentResponse> Comments);

/// <summary>Enthält eine gefilterte Seite von Aufgaben sowie die Zeitzone der Organisation.</summary>
public sealed record TaskListResponse(
    IReadOnlyList<TaskResponse> Items,
    int TotalCount,
    int Page,
    int PageSize,
    string TimeZone);
