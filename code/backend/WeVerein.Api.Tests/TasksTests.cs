using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Aufgabenpflege, Filter, Gruppenbeschränkungen, Statuswechsel und Kommentare.</summary>
public sealed class TasksTests
{
    /// <summary>Verlangt Titel, prüft Status und Organisationszugehörigkeit und protokolliert die Anlage.</summary>
    [Fact]
    public async Task CreatingTaskRequiresTitleAndValidAssigneesAndRecordsAudit()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var colleagueId = Guid.NewGuid();
        var deletedId = Guid.NewGuid();
        var foreignOrganizationId = Guid.NewGuid();
        var foreignAdministratorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedOrganization(db, foreignOrganizationId, "Fremdverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Lovelace", "ada@example.invalid");
        SeedAdministrator(db, organizationId, colleagueId, "Grace", "Hopper", "grace@example.invalid");
        SeedAdministrator(db, organizationId, deletedId, "Gelöscht", "Konto", "deleted@example.invalid", "Deleted");
        SeedAdministrator(db, foreignOrganizationId, foreignAdministratorId, "Fremd", "Konto", "fremd@example.invalid");
        await db.SaveChangesAsync();

        var missingTitle = await CreateController(db, organizationId, actorId).CreateTask(new TaskRequest { Title = " " }, CancellationToken.None);
        var missingErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(missingTitle.Result).Value).Errors;
        Assert.Contains(nameof(TaskRequest.Title), missingErrors.Keys);

        var invalidStatus = await CreateController(db, organizationId, actorId).CreateTask(new TaskRequest { Title = "Aufgabe", Status = "Unknown" }, CancellationToken.None);
        var statusErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalidStatus.Result).Value).Errors;
        Assert.Contains(nameof(TaskRequest.Status), statusErrors.Keys);

        var foreignAssignee = await CreateController(db, organizationId, actorId).CreateTask(new TaskRequest
        {
            Title = "Fremde Zuweisung",
            AssigneeIds = [foreignAdministratorId]
        }, CancellationToken.None);
        var assigneeErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(foreignAssignee.Result).Value).Errors;
        Assert.Contains("request", assigneeErrors.Keys);
        var deletedAssignee = await CreateController(db, organizationId, actorId).CreateTask(new TaskRequest
        {
            Title = "Gelöschte Zuweisung",
            AssigneeIds = [deletedId]
        }, CancellationToken.None);
        var deletedErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(deletedAssignee.Result).Value).Errors;
        Assert.Contains("request", deletedErrors.Keys);
        Assert.Empty(await db.OrganizationTasks.ToListAsync());

        var dueAt = new DateOnly(2027, 3, 15);
        var created = await CreateController(db, organizationId, actorId).CreateTask(new TaskRequest
        {
            Title = "Jahresbericht vorbereiten",
            Description = "Zahlen abstimmen",
            Status = "Open",
            DueAt = dueAt,
            AssigneeIds = [actorId, colleagueId]
        }, CancellationToken.None);

        var response = Assert.IsType<TaskResponse>(Assert.IsType<CreatedAtActionResult>(created.Result).Value);
        Assert.Equal("Jahresbericht vorbereiten", response.Title);
        Assert.Equal("Zahlen abstimmen", response.Description);
        Assert.Equal(dueAt, response.DueAt);
        Assert.Equal(actorId, response.CreatedBy);
        Assert.Equal([actorId, colleagueId], response.AssigneeIds);
        Assert.Equal(["Ada Lovelace", "Grace Hopper"], response.AssigneeNames);
        var audits = await db.AuditEntries.Where(entry => entry.OrganizationId == organizationId && entry.EntityType == "Task").ToListAsync();
        Assert.Contains(audits, entry => entry.Action == "TaskCreated" && entry.AdministratorId == actorId);
        Assert.Contains(audits, entry => entry.Action == "TaskAssigned" && entry.AdministratorId == actorId);

        var options = await CreateController(db, organizationId, actorId).GetOptions(CancellationToken.None);
        var optionResponse = Assert.IsType<TaskOptionsResponse>(Assert.IsType<OkObjectResult>(options.Result).Value);
        Assert.Equal(2, optionResponse.Assignees.Count);
        Assert.Contains(optionResponse.Assignees, option => option.AdministratorId == colleagueId && option.Name == "Grace Hopper");
    }

    /// <summary>Filtert die Liste nach Status, Zuständigkeit und Fälligkeit und behält erledigte Aufgaben.</summary>
    [Fact]
    public async Task TaskListFiltersByStatusAssigneeDueDateAndKeepsCompletedHistory()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var foreignOrganizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var colleagueId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedOrganization(db, foreignOrganizationId, "Fremdverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Lovelace", "ada@example.invalid");
        SeedAdministrator(db, organizationId, colleagueId, "Grace", "Hopper", "grace@example.invalid");
        await db.SaveChangesAsync();
        var service = new TaskService(db);
        var open = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest
        {
            Title = "Offene Aufgabe", DueAt = new DateOnly(2027, 1, 10), AssigneeIds = [actorId]
        }, CancellationToken.None);
        var progress = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest
        {
            Title = "Laufende Aufgabe", Status = "InProgress", DueAt = new DateOnly(2027, 1, 20), AssigneeIds = [colleagueId]
        }, CancellationToken.None);
        var done = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest
        {
            Title = "Erledigte Aufgabe", Status = "Done", DueAt = new DateOnly(2027, 1, 5), AssigneeIds = [actorId]
        }, CancellationToken.None);
        var unassigned = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest
        {
            Title = "Ohne Zuständigkeit", DueAt = new DateOnly(2027, 1, 25)
        }, CancellationToken.None);
        await service.CreateTaskAsync(foreignOrganizationId, Guid.NewGuid(), new TaskRequest
        {
            Title = "Fremde Aufgabe", DueAt = new DateOnly(2027, 1, 10)
        }, CancellationToken.None);
        var controller = CreateController(db, organizationId, actorId);

        var all = Assert.IsType<TaskListResponse>(Assert.IsType<OkObjectResult>(
            (await controller.GetTasks(new TaskQuery(), CancellationToken.None)).Result).Value);
        Assert.Equal(4, all.TotalCount);
        Assert.DoesNotContain(all.Items, item => item.Title == "Fremde Aufgabe");
        Assert.Contains(all.Items, item => item.TaskId == done.TaskId && item.Status == "Done");

        var byStatus = await service.GetTasksAsync(organizationId, actorId, new TaskQuery { Status = "Done" }, CancellationToken.None);
        Assert.Equal(done.TaskId, Assert.Single(byStatus.Items).TaskId);
        var byAssignee = await service.GetTasksAsync(organizationId, actorId, new TaskQuery { AssigneeId = colleagueId }, CancellationToken.None);
        Assert.Equal(progress.TaskId, Assert.Single(byAssignee.Items).TaskId);
        var byDue = await service.GetTasksAsync(organizationId, actorId, new TaskQuery
        {
            DueFrom = new DateOnly(2027, 1, 15), DueTo = new DateOnly(2027, 1, 31)
        }, CancellationToken.None);
        Assert.Equal(2, byDue.TotalCount);
        Assert.Contains(byDue.Items, item => item.TaskId == progress.TaskId);
        Assert.Contains(byDue.Items, item => item.TaskId == unassigned.TaskId);
        Assert.DoesNotContain(byDue.Items, item => item.TaskId == open.TaskId || item.TaskId == done.TaskId);
        var withoutAssignee = await service.GetTasksAsync(organizationId, actorId, new TaskQuery { Unassigned = true }, CancellationToken.None);
        Assert.Equal(unassigned.TaskId, Assert.Single(withoutAssignee.Items).TaskId);

        var invalid = await controller.GetTasks(new TaskQuery { Status = "Fertig" }, CancellationToken.None);
        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value).Errors;
        Assert.Contains(nameof(TaskQuery.Status), errors.Keys);
        var invalidRange = await controller.GetTasks(new TaskQuery
        {
            DueFrom = new DateOnly(2027, 2, 1), DueTo = new DateOnly(2027, 1, 1)
        }, CancellationToken.None);
        var rangeErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalidRange.Result).Value).Errors;
        Assert.Contains(nameof(TaskQuery.DueTo), rangeErrors.Keys);
    }

    /// <summary>Beschränkt gruppenbezogene Aufgaben auf Konten mit gültiger Gruppenzuordnung.</summary>
    [Fact]
    public async Task GroupRestrictedTasksRequireActiveGroupAssignment()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var groupAdminId = Guid.NewGuid();
        var expiredAdminId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ohne", "Gruppe", "ohne@example.invalid");
        SeedAdministrator(db, organizationId, groupAdminId, "Mit", "Gruppe", "mit@example.invalid");
        SeedAdministrator(db, organizationId, expiredAdminId, "Alt", "Gruppe", "alt@example.invalid");
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Vorstand" });
        db.GroupAssignments.AddRange(
            new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId,
                AdministratorId = groupAdminId, ValidFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
            },
            new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId,
                AdministratorId = expiredAdminId, ValidUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
            });
        await db.SaveChangesAsync();
        var service = new TaskService(db);
        var actorController = CreateController(db, organizationId, actorId);
        var groupController = CreateController(db, organizationId, groupAdminId);
        var expiredController = CreateController(db, organizationId, expiredAdminId);

        var forbiddenCreate = await CreateController(db, organizationId, actorId).CreateTask(new TaskRequest
        {
            Title = "Gruppenaufgabe", GroupId = groupId
        }, CancellationToken.None);
        Assert.IsType<ForbidResult>(forbiddenCreate.Result);

        var unrestricted = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest { Title = "Allgemein" }, CancellationToken.None);
        await db.SaveChangesAsync();
        var groupTask = new OrganizationTask
        {
            TaskId = Guid.NewGuid(), OrganizationId = organizationId, Title = "Vorstandsaufgabe",
            Status = "Open", CreatedBy = groupAdminId, GroupId = groupId
        };
        db.OrganizationTasks.Add(groupTask);
        await db.SaveChangesAsync();

        var actorList = await service.GetTasksAsync(organizationId, actorId, new TaskQuery(), CancellationToken.None);
        Assert.Equal(unrestricted.TaskId, Assert.Single(actorList.Items).TaskId);
        var groupList = await service.GetTasksAsync(organizationId, groupAdminId, new TaskQuery(), CancellationToken.None);
        Assert.Equal(2, groupList.TotalCount);
        Assert.Contains(groupList.Items, item => item.TaskId == groupTask.TaskId && item.GroupName == "Vorstand");
        var expiredList = await service.GetTasksAsync(organizationId, expiredAdminId, new TaskQuery(), CancellationToken.None);
        Assert.Equal(unrestricted.TaskId, Assert.Single(expiredList.Items).TaskId);

        Assert.IsType<NotFoundResult>((await actorController.GetTask(groupTask.TaskId, CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>((await expiredController.GetTask(groupTask.TaskId, CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await groupController.GetTask(groupTask.TaskId, CancellationToken.None)).Result);

        var forbiddenComment = await actorController.AddComment(groupTask.TaskId,
            new TaskCommentRequest { Body = "Darf nicht" }, CancellationToken.None);
        Assert.IsType<NotFoundResult>(forbiddenComment.Result);
        var allowedComment = await groupController.AddComment(groupTask.TaskId,
            new TaskCommentRequest { Body = "Sichtbar" }, CancellationToken.None);
        Assert.Equal(StatusCodes.Status201Created, Assert.IsType<ObjectResult>(allowedComment.Result).StatusCode);

        var forbiddenUpdate = await actorController.UpdateTask(groupTask.TaskId,
            new UpdateTaskRequest { Status = "Done" }, CancellationToken.None);
        Assert.IsType<NotFoundResult>(forbiddenUpdate.Result);
        Assert.IsType<NotFoundResult>(await actorController.DeleteTask(groupTask.TaskId, true, CancellationToken.None));
        var forbiddenMove = await actorController.UpdateTask(unrestricted.TaskId,
            new UpdateTaskRequest { GroupId = groupId }, CancellationToken.None);
        Assert.IsType<ForbidResult>(forbiddenMove.Result);

        var actorOptions = await service.GetOptionsAsync(organizationId, actorId, CancellationToken.None);
        Assert.Empty(actorOptions.Groups);
        var groupOptions = await service.GetOptionsAsync(organizationId, groupAdminId, CancellationToken.None);
        Assert.Equal(groupId, Assert.Single(groupOptions.Groups).GroupId);
    }

    /// <summary>Speichert Statuswechsel und Kommentare mit Autor, Zeitpunkt und chronologischer Reihenfolge.</summary>
    [Fact]
    public async Task TaskStatusChangesAndCommentsArePersistedChronologically()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Lovelace", "ada@example.invalid");
        await db.SaveChangesAsync();
        var service = new TaskService(db);
        var controller = CreateController(db, organizationId, actorId);
        var created = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest
        {
            Title = "Bericht schreiben", Description = "Kurzfassung", DueAt = new DateOnly(2027, 4, 1)
        }, CancellationToken.None);

        var invalid = await controller.UpdateTask(created.TaskId, new UpdateTaskRequest { Status = "Fertig" }, CancellationToken.None);
        var invalidErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value).Errors;
        Assert.Contains(nameof(UpdateTaskRequest.Status), invalidErrors.Keys);

        var completed = await CreateController(db, organizationId, actorId).UpdateTask(created.TaskId, new UpdateTaskRequest
        {
            Status = "Done", Description = "", ClearDueAt = true
        }, CancellationToken.None);
        var completedResponse = Assert.IsType<TaskResponse>(Assert.IsType<OkObjectResult>(completed.Result).Value);
        Assert.Equal("Done", completedResponse.Status);
        Assert.Null(completedResponse.Description);
        Assert.Null(completedResponse.DueAt);
        var audits = await db.AuditEntries.Where(entry => entry.OrganizationId == organizationId && entry.EntityType == "Task").ToListAsync();
        Assert.Contains(audits, entry => entry.Action == "TaskCompleted" && entry.EntityId == created.TaskId && entry.AdministratorId == actorId);

        var listAfterCompletion = await service.GetTasksAsync(organizationId, actorId, new TaskQuery(), CancellationToken.None);
        Assert.Equal(created.TaskId, Assert.Single(listAfterCompletion.Items).TaskId);

        var emptyComment = await CreateController(db, organizationId, actorId).AddComment(created.TaskId, new TaskCommentRequest { Body = " " }, CancellationToken.None);
        var emptyErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(emptyComment.Result).Value).Errors;
        Assert.Contains(nameof(TaskCommentRequest.Body), emptyErrors.Keys);

        var first = await CreateController(db, organizationId, actorId).AddComment(created.TaskId,
            new TaskCommentRequest { Body = "Erste Rückfrage" }, CancellationToken.None);
        var firstComment = Assert.IsType<TaskCommentResponse>(Assert.IsType<ObjectResult>(first.Result).Value);
        Assert.Equal(StatusCodes.Status201Created, ((ObjectResult)first.Result!).StatusCode);
        Assert.Equal(actorId, firstComment.AuthorId);
        Assert.Equal("Ada Lovelace", firstComment.AuthorName);
        Assert.NotEqual(default, firstComment.CreatedAt);
        await Task.Delay(10);
        var second = await CreateController(db, organizationId, actorId).AddComment(created.TaskId,
            new TaskCommentRequest { Body = "Rückmeldung dokumentiert" }, CancellationToken.None);
        var secondComment = Assert.IsType<TaskCommentResponse>(Assert.IsType<ObjectResult>(second.Result).Value);

        var commentsResult = await CreateController(db, organizationId, actorId).GetComments(created.TaskId, CancellationToken.None);
        var comments = Assert.IsType<TaskCommentResponse[]>(Assert.IsType<OkObjectResult>(commentsResult.Result).Value);
        Assert.Equal([firstComment.TaskCommentId, secondComment.TaskCommentId], comments.Select(item => item.TaskCommentId));
        Assert.True(comments[0].CreatedAt <= comments[1].CreatedAt);
        var stored = await db.TaskComments.Where(item => item.OrganizationId == organizationId && item.TaskId == created.TaskId).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, comment =>
        {
            Assert.Equal(actorId, comment.AuthorId);
            Assert.NotEqual(default, comment.CreatedAt);
        });
    }

    /// <summary>Löscht nur erledigte oder abgebrochene Aufgaben nach Bestätigung samt Kommentaren und protokolliert das Löschen.</summary>
    [Fact]
    public async Task DeletingTaskRequiresConfirmationFinishedStatusAndRemovesComments()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Lovelace", "ada@example.invalid");
        await db.SaveChangesAsync();
        var service = new TaskService(db);
        var controller = CreateController(db, organizationId, actorId);
        var open = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest { Title = "Offen" }, CancellationToken.None);
        var done = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest { Title = "Erledigt", Status = "Done" }, CancellationToken.None);
        var cancelled = await service.CreateTaskAsync(organizationId, actorId, new TaskRequest { Title = "Abgebrochen", Status = "Cancelled" }, CancellationToken.None);
        Assert.IsType<ObjectResult>((await controller.AddComment(done.TaskId,
            new TaskCommentRequest { Body = "Abschlussnotiz" }, CancellationToken.None)).Result);
        Assert.IsType<ObjectResult>((await controller.AddComment(cancelled.TaskId,
            new TaskCommentRequest { Body = "Begründung" }, CancellationToken.None)).Result);

        Assert.IsType<BadRequestObjectResult>(await controller.DeleteTask(open.TaskId, false, CancellationToken.None));
        var conflict = Assert.IsType<ConflictObjectResult>(await controller.DeleteTask(open.TaskId, true, CancellationToken.None));
        Assert.Contains("erledigte", Assert.IsType<ProblemDetails>(conflict.Value).Title);
        Assert.NotNull(await db.OrganizationTasks.FindAsync(open.TaskId));

        Assert.IsType<NoContentResult>(await controller.DeleteTask(done.TaskId, true, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.DeleteTask(cancelled.TaskId, true, CancellationToken.None));
        Assert.Null(await db.OrganizationTasks.FindAsync(done.TaskId));
        Assert.Null(await db.OrganizationTasks.FindAsync(cancelled.TaskId));
        Assert.Empty(await db.TaskComments.ToListAsync());
        Assert.Contains(await db.AuditEntries.Where(entry => entry.Action == "TaskDeleted").ToListAsync(),
            entry => entry.EntityId == done.TaskId && entry.AdministratorId == actorId);
        Assert.IsType<NotFoundResult>(await controller.DeleteTask(Guid.NewGuid(), true, CancellationToken.None));
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank für einen Testfall.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    /// <summary>Erstellt einen Aufgabencontroller mit angemeldetem Administrationskonto.</summary>
    private static TasksController CreateController(WeVereinDbContext db, Guid organizationId, Guid actorId) =>
        new(new TaskService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim("organization_id", organizationId.ToString()),
                        new Claim(ClaimTypes.NameIdentifier, actorId.ToString())
                    ], "test"))
                }
            }
        };

    /// <summary>Legt eine Organisation mit fester Zeitzone im Testkontext an.</summary>
    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId, string name) =>
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId,
            Name = name,
            TimeZone = "Europe/Berlin",
            CreatedAt = DateTimeOffset.UtcNow
        });

    /// <summary>Legt ein aktives Administrationskonto mit Anzeigenamen im Testkontext an.</summary>
    private static void SeedAdministrator(
        WeVereinDbContext db, Guid organizationId, Guid administratorId,
        string firstName, string lastName, string email, string status = "Active") =>
        db.Users.Add(new Administrator
        {
            Id = administratorId,
            OrganizationId = organizationId,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            FirstName = firstName,
            LastName = lastName,
            Status = status
        });
}
