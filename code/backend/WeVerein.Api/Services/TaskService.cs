using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet organisationsgebundene Aufgaben, Kommentare und Gruppenbeschränkungen.</summary>
public sealed class TaskService(WeVereinDbContext db) : ITaskService
{
    /// <summary>Die zulässigen fachlichen Statuswerte einer Aufgabe.</summary>
    public static readonly string[] Statuses = ["Open", "InProgress", "Done", "Cancelled"];

    /// <summary>Liefert die für das Konto sichtbaren Aufgaben gefiltert und seitenweise.</summary>
    public async Task<TaskListResponse> GetTasksAsync(
        Guid organizationId, Guid administratorId, TaskQuery query, CancellationToken cancellationToken)
    {
        if (query.Status is not null && !Statuses.Contains(query.Status, StringComparer.Ordinal))
            throw new ArgumentException("Status must be Open, InProgress, Done, or Cancelled.");
        if (query.AssigneeId is { } assigneeId && query.Unassigned)
            throw new ArgumentException("AssigneeId and Unassigned cannot be combined.");
        if (query.DueFrom is { } dueFrom && query.DueTo is { } dueTo && dueFrom > dueTo)
            throw new ArgumentException("DueTo cannot be earlier than DueFrom.");

        var groupIds = (await ActiveGroupIdsAsync(organizationId, administratorId, cancellationToken)).ToArray();
        var tasksQuery = db.OrganizationTasks.AsNoTracking().Where(task => task.OrganizationId == organizationId);
        if (!string.IsNullOrWhiteSpace(query.Status))
            tasksQuery = tasksQuery.Where(task => task.Status == query.Status);
        if (query.DueFrom is { } from)
            tasksQuery = tasksQuery.Where(task => task.DueAt != null && task.DueAt >= from);
        if (query.DueTo is { } to)
            tasksQuery = tasksQuery.Where(task => task.DueAt != null && task.DueAt <= to);
        if (query.GroupId is { } groupId)
            tasksQuery = tasksQuery.Where(task => task.GroupId == groupId);
        tasksQuery = groupIds.Length == 0
            ? tasksQuery.Where(task => task.GroupId == null)
            : tasksQuery.Where(task => task.GroupId == null || groupIds.Contains(task.GroupId.Value));

        var candidates = await tasksQuery.ToListAsync(cancellationToken);
        if (query.Unassigned)
            candidates = candidates.Where(task => ReadGuidList(task.AssigneeIds).Count == 0).ToList();
        else if (query.AssigneeId is { } assignee)
            candidates = candidates.Where(task => ReadGuidList(task.AssigneeIds).Contains(assignee)).ToList();

        var ordered = candidates
            .OrderBy(task => task.Status is "Done" or "Cancelled")
            .ThenBy(task => task.DueAt ?? DateOnly.MaxValue)
            .ThenBy(task => task.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(task => task.TaskId)
            .ToArray();
        var total = ordered.Length;
        var page = ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray();
        var items = await BuildResponsesAsync(organizationId, page, cancellationToken);
        var timeZone = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleOrDefaultAsync(cancellationToken) ?? "UTC";
        return new TaskListResponse(items, total, query.Page, query.PageSize, timeZone);
    }

    /// <summary>Liefert eine einzelne sichtbare Aufgabe samt Kommentaren.</summary>
    public async Task<TaskResponse?> GetTaskAsync(
        Guid organizationId, Guid administratorId, Guid taskId, CancellationToken cancellationToken)
    {
        var task = await db.OrganizationTasks.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.TaskId == taskId, cancellationToken);
        if (task is null || !await CanAccessAsync(organizationId, administratorId, task, cancellationToken))
            return null;
        return (await BuildResponsesAsync(organizationId, [task], cancellationToken))[0];
    }

    /// <summary>Liefert zuweisbare Konten und zugängliche Gruppen für die Aufgabenpflege.</summary>
    public async Task<TaskOptionsResponse> GetOptionsAsync(
        Guid organizationId, Guid administratorId, CancellationToken cancellationToken)
    {
        var administrators = await db.Users.AsNoTracking()
            .Where(user => user.OrganizationId == organizationId && user.Status == "Active")
            .Select(user => new { user.Id, user.FirstName, user.LastName, user.Email })
            .ToListAsync(cancellationToken);
        var assignees = administrators
            .Select(user => new TaskAssigneeOption(user.Id, DisplayName(user.FirstName, user.LastName, user.Email), user.Email ?? ""))
            .OrderBy(user => user.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(user => user.Email, StringComparer.Ordinal)
            .ToArray();
        var groupIds = (await ActiveGroupIdsAsync(organizationId, administratorId, cancellationToken)).ToArray();
        GroupOptionResponse[] groups = groupIds.Length == 0
            ? []
            : await db.Groups.AsNoTracking()
                .Where(group => group.OrganizationId == organizationId && groupIds.Contains(group.GroupId))
                .OrderBy(group => group.Name)
                .Select(group => new GroupOptionResponse(group.GroupId, group.Name))
                .ToArrayAsync(cancellationToken);
        return new TaskOptionsResponse(assignees, groups);
    }

    /// <summary>Legt eine Aufgabe nach serverseitiger Prüfung an und protokolliert sie.</summary>
    public async Task<TaskResponse> CreateTaskAsync(
        Guid organizationId, Guid actorId, TaskRequest request, CancellationToken cancellationToken)
    {
        var title = NormalizeTitle(request.Title);
        var description = NormalizeDescription(request.Description);
        var status = string.IsNullOrWhiteSpace(request.Status) ? "Open" : request.Status.Trim();
        EnsureStatus(status);
        var assignees = await ValidateAssigneesAsync(organizationId, request.AssigneeIds, cancellationToken);
        if (request.GroupId is { } groupId)
            await EnsureGroupAccessAsync(organizationId, actorId, groupId, cancellationToken);
        var task = new OrganizationTask
        {
            TaskId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Title = title,
            Description = description,
            DueAt = request.DueAt,
            Status = status,
            CreatedBy = actorId,
            AssigneeIds = JsonSerializer.Serialize(assignees),
            GroupId = request.GroupId
        };
        db.OrganizationTasks.Add(task);
        AddAudit(organizationId, actorId, task.TaskId, "TaskCreated", "Aufgabe angelegt.");
        if (assignees.Count > 0)
            AddAudit(organizationId, actorId, task.TaskId, "TaskAssigned", "Aufgabe zugewiesen.");
        await db.SaveChangesAsync(cancellationToken);
        return (await BuildResponsesAsync(organizationId, [task], cancellationToken))[0];
    }

    /// <summary>Aktualisiert eine sichtbare Aufgabe und protokolliert Status- und Zuweisungsänderungen.</summary>
    public async Task<TaskResponse?> UpdateTaskAsync(
        Guid organizationId, Guid actorId, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        if (request.GroupId is not null && request.ClearGroupId)
            throw new ArgumentException("GroupId and ClearGroupId cannot be combined.");
        if (request.DueAt is not null && request.ClearDueAt)
            throw new ArgumentException("DueAt and ClearDueAt cannot be combined.");
        var task = await db.OrganizationTasks
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.TaskId == taskId, cancellationToken);
        if (task is null || !await CanAccessAsync(organizationId, actorId, task, cancellationToken))
            return null;

        var changed = new List<string>();
        if (request.Title is not null)
        {
            var title = NormalizeTitle(request.Title);
            if (task.Title != title) { task.Title = title; changed.Add("Title"); }
        }
        if (request.Description is not null)
        {
            var description = NormalizeDescription(request.Description);
            if (task.Description != description) { task.Description = description; changed.Add("Description"); }
        }
        if (request.Status is not null)
        {
            var status = request.Status.Trim();
            EnsureStatus(status);
            if (task.Status != status) { task.Status = status; changed.Add("Status"); }
        }
        if (request.ClearDueAt && task.DueAt is not null)
        {
            task.DueAt = null;
            changed.Add("DueAt");
        }
        else if (request.DueAt is { } dueAt && task.DueAt != dueAt)
        {
            task.DueAt = dueAt;
            changed.Add("DueAt");
        }
        if (request.AssigneeIds is not null)
        {
            var assignees = await ValidateAssigneesAsync(organizationId, request.AssigneeIds, cancellationToken);
            var serialized = JsonSerializer.Serialize(assignees);
            if (task.AssigneeIds != serialized)
            {
                task.AssigneeIds = serialized;
                changed.Add("AssigneeIds");
            }
        }
        if (request.ClearGroupId && task.GroupId is not null)
        {
            task.GroupId = null;
            changed.Add("GroupId");
        }
        else if (request.GroupId is { } groupId && task.GroupId != groupId)
        {
            await EnsureGroupAccessAsync(organizationId, actorId, groupId, cancellationToken);
            task.GroupId = groupId;
            changed.Add("GroupId");
        }

        if (changed.Count == 0)
            return (await BuildResponsesAsync(organizationId, [task], cancellationToken))[0];

        var action = changed.Contains("Status")
            ? (task.Status == "Done" ? "TaskCompleted" : "TaskStatusChanged")
            : changed.Contains("AssigneeIds") ? "TaskAssigned" : "TaskUpdated";
        var summary = action switch
        {
            "TaskCompleted" => "Aufgabe abgeschlossen.",
            "TaskStatusChanged" => "Aufgabenstatus geändert.",
            "TaskAssigned" => "Zuständigkeit geändert.",
            _ => $"Aufgabe geändert: {string.Join(", ", changed)}"
        };
        AddAudit(organizationId, actorId, task.TaskId, action, summary);
        if (changed.Contains("Status") && changed.Count > 1 && task.Status == "Done")
            AddAudit(organizationId, actorId, task.TaskId, "TaskUpdated", $"Aufgabe geändert: {string.Join(", ", changed)}");
        await db.SaveChangesAsync(cancellationToken);
        return (await BuildResponsesAsync(organizationId, [task], cancellationToken))[0];
    }

    /// <summary>Löscht eine erledigte oder abgebrochene sichtbare Aufgabe samt Kommentaren nach Bestätigung.</summary>
    public async Task<bool> DeleteTaskAsync(
        Guid organizationId, Guid actorId, Guid taskId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Das Löschen der Aufgabe muss ausdrücklich bestätigt werden.");
        var task = await db.OrganizationTasks
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.TaskId == taskId, cancellationToken);
        if (task is null || !await CanAccessAsync(organizationId, actorId, task, cancellationToken)) return false;
        if (task.Status is not ("Done" or "Cancelled"))
            throw new InvalidOperationException("Nur erledigte oder abgebrochene Aufgaben können gelöscht werden.");
        var comments = await db.TaskComments
            .Where(item => item.OrganizationId == organizationId && item.TaskId == taskId)
            .ToListAsync(cancellationToken);
        db.TaskComments.RemoveRange(comments);
        db.OrganizationTasks.Remove(task);
        AddAudit(organizationId, actorId, taskId, "TaskDeleted", "Aufgabe gelöscht.");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Liefert die Kommentare einer sichtbaren Aufgabe chronologisch.</summary>
    public async Task<IReadOnlyList<TaskCommentResponse>?> GetCommentsAsync(
        Guid organizationId, Guid administratorId, Guid taskId, CancellationToken cancellationToken)
    {
        var task = await db.OrganizationTasks.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.TaskId == taskId, cancellationToken);
        if (task is null || !await CanAccessAsync(organizationId, administratorId, task, cancellationToken))
            return null;
        return await LoadCommentsAsync(organizationId, taskId, cancellationToken);
    }

    /// <summary>Speichert einen neuen Kommentar mit verfassendem Konto und Zeitpunkt.</summary>
    public async Task<TaskCommentResponse?> AddCommentAsync(
        Guid organizationId, Guid actorId, Guid taskId, TaskCommentRequest request, CancellationToken cancellationToken)
    {
        var body = request.Body?.Trim() ?? "";
        if (body.Length == 0 || body.Length > 5000)
            throw new ArgumentException("Body is required and cannot exceed 5000 characters.");
        var task = await db.OrganizationTasks.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.TaskId == taskId, cancellationToken);
        if (task is null || !await CanAccessAsync(organizationId, actorId, task, cancellationToken))
            return null;
        var comment = new TaskComment
        {
            TaskCommentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            TaskId = taskId,
            AuthorId = actorId,
            Body = body,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.TaskComments.Add(comment);
        AddAudit(organizationId, actorId, taskId, "TaskCommentAdded", "Kommentar ergänzt.");
        await db.SaveChangesAsync(cancellationToken);
        var author = await db.Users.AsNoTracking()
            .Where(user => user.OrganizationId == organizationId && user.Id == actorId)
            .Select(user => new { user.FirstName, user.LastName, user.Email })
            .SingleOrDefaultAsync(cancellationToken);
        return new TaskCommentResponse(comment.TaskCommentId, comment.TaskId, comment.AuthorId,
            DisplayName(author?.FirstName, author?.LastName, author?.Email), comment.Body, comment.CreatedAt);
    }

    /// <summary>Ermittelt die aktuell gültigen Gruppen eines Administrationskontos.</summary>
    private async Task<HashSet<Guid>> ActiveGroupIdsAsync(
        Guid organizationId, Guid administratorId, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var groupIds = await db.GroupAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.AdministratorId == administratorId &&
                (item.ValidFrom == null || item.ValidFrom <= today) &&
                (item.ValidUntil == null || item.ValidUntil >= today))
            .Select(item => item.GroupId)
            .ToListAsync(cancellationToken);
        if (groupIds.Count == 0) return [];
        var existing = await db.Groups.AsNoTracking()
            .Where(group => group.OrganizationId == organizationId && !group.IsDeleted && groupIds.Contains(group.GroupId))
            .Select(group => group.GroupId)
            .ToListAsync(cancellationToken);
        return existing.ToHashSet();
    }

    /// <summary>Prüft, ob eine Aufgabe für das Konto sichtbar ist.</summary>
    private async Task<bool> CanAccessAsync(
        Guid organizationId, Guid administratorId, OrganizationTask task, CancellationToken cancellationToken)
    {
        if (task.OrganizationId != organizationId) return false;
        if (task.GroupId is null) return true;
        var groupIds = await ActiveGroupIdsAsync(organizationId, administratorId, cancellationToken);
        return groupIds.Contains(task.GroupId.Value);
    }

    /// <summary>Prüft Existenz und aktive Gruppenzuordnung für eine Gruppenbeschränkung.</summary>
    private async Task EnsureGroupAccessAsync(
        Guid organizationId, Guid administratorId, Guid groupId, CancellationToken cancellationToken)
    {
        var exists = await db.Groups.AsNoTracking().AnyAsync(group =>
            group.OrganizationId == organizationId && group.GroupId == groupId && !group.IsDeleted, cancellationToken);
        if (!exists)
            throw new ArgumentException("The selected group is not available in this organization.");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var assigned = await db.GroupAssignments.AsNoTracking().AnyAsync(item =>
            item.OrganizationId == organizationId && item.GroupId == groupId && item.AdministratorId == administratorId &&
            (item.ValidFrom == null || item.ValidFrom <= today) &&
            (item.ValidUntil == null || item.ValidUntil >= today), cancellationToken);
        if (!assigned)
            throw new UnauthorizedAccessException("The selected group requires an active group assignment.");
    }

    /// <summary>Prüft Titel und liefert die bereinigte Zeichenkette.</summary>
    private static string NormalizeTitle(string? value)
    {
        var title = value?.Trim() ?? "";
        if (title.Length == 0 || title.Length > 300)
            throw new ArgumentException("Title is required and cannot exceed 300 characters.");
        return title;
    }

    /// <summary>Bereinigt die optionale Beschreibung und prüft ihre Länge.</summary>
    private static string? NormalizeDescription(string? value)
    {
        var description = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (description?.Length > 5000)
            throw new ArgumentException("Description cannot exceed 5000 characters.");
        return description;
    }

    /// <summary>Stellt sicher, dass der Aufgabenstatus definiert ist.</summary>
    private static void EnsureStatus(string status)
    {
        if (!Statuses.Contains(status, StringComparer.Ordinal))
            throw new ArgumentException("Status must be Open, InProgress, Done, or Cancelled.");
    }

    /// <summary>Prüft Organisationszugehörigkeit aller zuzuweisenden Konten und entfernt Dubletten.</summary>
    private async Task<IReadOnlyList<Guid>> ValidateAssigneesAsync(
        Guid organizationId, IReadOnlyList<Guid>? assigneeIds, CancellationToken cancellationToken)
    {
        if (assigneeIds is null || assigneeIds.Count == 0) return [];
        if (assigneeIds.Any(id => id == Guid.Empty))
            throw new ArgumentException("AssigneeIds must not contain empty identifiers.");
        var normalized = assigneeIds.Distinct().ToArray();
        var validCount = await db.Users.CountAsync(user =>
            user.OrganizationId == organizationId && user.Status != "Deleted" && normalized.Contains(user.Id), cancellationToken);
        if (validCount != normalized.Length)
            throw new ArgumentException("One or more assigned persons do not belong to this organization.");
        return normalized;
    }

    /// <summary>Lädt Kommentare einer Aufgabe mit Namen der verfassenden Konten in chronologischer Reihenfolge.</summary>
    private async Task<TaskCommentResponse[]> LoadCommentsAsync(
        Guid organizationId, Guid taskId, CancellationToken cancellationToken)
    {
        var comments = await db.TaskComments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.TaskId == taskId)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.TaskCommentId)
            .ToListAsync(cancellationToken);
        if (comments.Count == 0) return [];
        var authorIds = comments.Select(item => item.AuthorId).Distinct().ToArray();
        var authors = await db.Users.AsNoTracking()
            .Where(user => user.OrganizationId == organizationId && authorIds.Contains(user.Id))
            .Select(user => new { user.Id, user.FirstName, user.LastName, user.Email })
            .ToDictionaryAsync(user => user.Id, cancellationToken);
        return comments.Select(comment =>
        {
            authors.TryGetValue(comment.AuthorId, out var author);
            return new TaskCommentResponse(comment.TaskCommentId, comment.TaskId, comment.AuthorId,
                DisplayName(author?.FirstName, author?.LastName, author?.Email), comment.Body, comment.CreatedAt);
        }).ToArray();
    }

    /// <summary>Erzeugt die API-Antworten für eine Menge von Aufgaben samt Kommentaren und Anzeigenamen.</summary>
    private async Task<TaskResponse[]> BuildResponsesAsync(
        Guid organizationId, IReadOnlyList<OrganizationTask> tasks, CancellationToken cancellationToken)
    {
        if (tasks.Count == 0) return [];
        var taskIds = tasks.Select(item => item.TaskId).ToArray();
        var adminIds = tasks.SelectMany(item => ReadGuidList(item.AssigneeIds)).Distinct().ToArray();
        var comments = await db.TaskComments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && taskIds.Contains(item.TaskId))
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.TaskCommentId)
            .ToListAsync(cancellationToken);
        var allAdminIds = adminIds.Concat(comments.Select(item => item.AuthorId)).Distinct().ToArray();
        var administrators = await db.Users.AsNoTracking()
            .Where(user => user.OrganizationId == organizationId && allAdminIds.Contains(user.Id))
            .Select(user => new { user.Id, user.FirstName, user.LastName, user.Email })
            .ToDictionaryAsync(user => user.Id, user => DisplayName(user.FirstName, user.LastName, user.Email),
                cancellationToken);
        var groupIds = tasks.Where(item => item.GroupId != null).Select(item => item.GroupId!.Value).Distinct().ToArray();
        var groups = groupIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Groups.AsNoTracking()
                .Where(group => group.OrganizationId == organizationId && groupIds.Contains(group.GroupId))
                .ToDictionaryAsync(group => group.GroupId, group => group.Name, cancellationToken);
        return tasks.Select(task =>
        {
            var assigneeIds = ReadGuidList(task.AssigneeIds);
            return new TaskResponse(
                task.TaskId,
                task.Title,
                task.Description,
                task.Status,
                task.DueAt,
                task.CreatedBy,
                assigneeIds,
                assigneeIds.Select(id => administrators.GetValueOrDefault(id, "Unbekannt")).ToArray(),
                task.GroupId,
                task.GroupId is { } groupId ? groups.GetValueOrDefault(groupId) : null,
                comments.Where(comment => comment.TaskId == task.TaskId)
                    .Select(comment => new TaskCommentResponse(comment.TaskCommentId, comment.TaskId,
                        comment.AuthorId, administrators.GetValueOrDefault(comment.AuthorId, "Unbekannt"),
                        comment.Body, comment.CreatedAt))
                    .ToArray());
        }).ToArray();
    }

    /// <summary>Liest gespeicherte Kontokennungen defensiv aus dem JSON-Feld.</summary>
    private static IReadOnlyList<Guid> ReadGuidList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try
        {
            return JsonSerializer.Deserialize<Guid[]>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Erzeugt einen Anzeigenamen aus Vor- und Nachname oder Ersatzweise der E-Mail-Adresse.</summary>
    private static string DisplayName(string? firstName, string? lastName, string? email)
    {
        var name = string.Join(" ", new[] { firstName, lastName }.Where(part => !string.IsNullOrWhiteSpace(part))).Trim();
        return name.Length > 0 ? name : (string.IsNullOrWhiteSpace(email) ? "Unbekannt" : email);
    }

    /// <summary>Ergänzt einen Änderungsprotokolleintrag für eine Aufgabe.</summary>
    private void AddAudit(Guid organizationId, Guid actorId, Guid taskId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            EntityType = "Task",
            EntityId = taskId,
            Action = action,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = summary
        });
}
