using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet Aufgaben und Kommentare innerhalb der Organisation des angemeldeten Kontos.</summary>
[ApiController]
[Authorize(Policy = "TasksRead")]
[Route("api/tasks")]
public sealed class TasksController(ITaskService tasks) : ControllerBase
{
    /// <summary>Liefert die sichtbaren Aufgaben gefiltert und seitenweise.</summary>
    [HttpGet]
    public async Task<ActionResult<TaskListResponse>> GetTasks(
        [FromQuery] TaskQuery query, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var administratorId)) return Forbid();
        if (query.Page < 1 || query.PageSize is < 1 or > 100 ||
            (long)(query.Page - 1) * query.PageSize > int.MaxValue)
            ModelState.AddModelError(nameof(query.Page), "Page must be positive and PageSize must be between 1 and 100.");
        if (query.Status is not null && !TaskService.Statuses.Contains(query.Status, StringComparer.Ordinal))
            ModelState.AddModelError(nameof(query.Status), "Status must be Open, InProgress, Done, or Cancelled.");
        if (query.AssigneeId is { } assigneeId && assigneeId == Guid.Empty)
            ModelState.AddModelError(nameof(query.AssigneeId), "AssigneeId must not be empty.");
        if (query.AssigneeId is not null && query.Unassigned)
            ModelState.AddModelError(nameof(query.Unassigned), "AssigneeId and Unassigned cannot be combined.");
        if (query.DueFrom is { } dueFrom && query.DueTo is { } dueTo && dueFrom > dueTo)
            ModelState.AddModelError(nameof(query.DueTo), "DueTo cannot be earlier than DueFrom.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            return Ok(await tasks.GetTasksAsync(organizationId, administratorId, query, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(query), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liefert eine einzelne sichtbare Aufgabe samt Kommentaren.</summary>
    [HttpGet("{taskId:guid}")]
    public async Task<ActionResult<TaskResponse>> GetTask(Guid taskId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var administratorId)) return Forbid();
        var task = await tasks.GetTaskAsync(organizationId, administratorId, taskId, cancellationToken);
        return task is null ? NotFound() : Ok(task);
    }

    /// <summary>Liefert zuweisbare Konten und zugängliche Gruppen für die Aufgabenpflege.</summary>
    [HttpGet("options")]
    public async Task<ActionResult<TaskOptionsResponse>> GetOptions(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var administratorId)) return Forbid();
        return Ok(await tasks.GetOptionsAsync(organizationId, administratorId, cancellationToken));
    }

    /// <summary>Legt eine Aufgabe an.</summary>
    [HttpPost]
    [Authorize(Policy = "TasksWrite")]
    public async Task<ActionResult<TaskResponse>> CreateTask(TaskRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Validate(request);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var created = await tasks.CreateTaskAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(GetTask), new { taskId = created.TaskId }, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Aktualisiert eine Aufgabe einschließlich Status, Zuständigkeit und Fälligkeit.</summary>
    [HttpPatch("{taskId:guid}")]
    [Authorize(Policy = "TasksWrite")]
    public async Task<ActionResult<TaskResponse>> UpdateTask(
        Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.Title is not null && (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 300))
            ModelState.AddModelError(nameof(request.Title), "Title is required and cannot exceed 300 characters.");
        if (request.Description?.Trim().Length > 5000)
            ModelState.AddModelError(nameof(request.Description), "Description cannot exceed 5000 characters.");
        if (request.Status is not null && !TaskService.Statuses.Contains(request.Status, StringComparer.Ordinal))
            ModelState.AddModelError(nameof(request.Status), "Status must be Open, InProgress, Done, or Cancelled.");
        if (request.GroupId is not null && request.ClearGroupId)
            ModelState.AddModelError(nameof(request.ClearGroupId), "GroupId and ClearGroupId cannot be combined.");
        if (request.DueAt is not null && request.ClearDueAt)
            ModelState.AddModelError(nameof(request.ClearDueAt), "DueAt and ClearDueAt cannot be combined.");
        if (request.Title is null && request.Description is null && request.Status is null &&
            request.DueAt is null && !request.ClearDueAt && request.AssigneeIds is null &&
            request.GroupId is null && !request.ClearGroupId)
            ModelState.AddModelError(nameof(request), "Provide at least one field to update.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var updated = await tasks.UpdateTaskAsync(organizationId, actorId, taskId, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Löscht eine erledigte oder abgebrochene Aufgabe nach ausdrücklicher Bestätigung.</summary>
    [HttpDelete("{taskId:guid}")]
    [Authorize(Policy = "TasksWrite")]
    public async Task<IActionResult> DeleteTask(Guid taskId, [FromQuery] bool confirmed, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await tasks.DeleteTaskAsync(organizationId, actorId, taskId, confirmed, cancellationToken)
                ? NoContent()
                : NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            return Conflict();
        }
    }

    /// <summary>Liefert die Kommentare einer Aufgabe chronologisch.</summary>
    [HttpGet("{taskId:guid}/comments")]
    public async Task<ActionResult<IReadOnlyList<TaskCommentResponse>>> GetComments(
        Guid taskId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var administratorId)) return Forbid();
        var comments = await tasks.GetCommentsAsync(organizationId, administratorId, taskId, cancellationToken);
        return comments is null ? NotFound() : Ok(comments);
    }

    /// <summary>Speichert einen neuen Kommentar zu einer Aufgabe.</summary>
    [HttpPost("{taskId:guid}/comments")]
    [Authorize(Policy = "TasksWrite")]
    public async Task<ActionResult<TaskCommentResponse>> AddComment(
        Guid taskId, TaskCommentRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Body) || request.Body.Trim().Length > 5000)
            ModelState.AddModelError(nameof(request.Body), "Body is required and cannot exceed 5000 characters.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var created = await tasks.AddCommentAsync(organizationId, actorId, taskId, request, cancellationToken);
            return created is null ? NotFound() : StatusCode(StatusCodes.Status201Created, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Prüft Pflichtfeld, Status und zulässige Zuordnungen beim Anlegen.</summary>
    private void Validate(TaskRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 300)
            ModelState.AddModelError(nameof(request.Title), "Title is required and cannot exceed 300 characters.");
        if (request.Description?.Trim().Length > 5000)
            ModelState.AddModelError(nameof(request.Description), "Description cannot exceed 5000 characters.");
        if (request.Status is not null && !TaskService.Statuses.Contains(request.Status, StringComparer.Ordinal))
            ModelState.AddModelError(nameof(request.Status), "Status must be Open, InProgress, Done, or Cancelled.");
        if (request.AssigneeIds?.Any(id => id == Guid.Empty) == true)
            ModelState.AddModelError(nameof(request.AssigneeIds), "AssigneeIds must not contain empty identifiers.");
    }
}
