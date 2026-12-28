using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Sitzungen, Tagesordnungen, Protokolle, Beschlüsse, Anlagen und Sichtbarkeit.</summary>
public sealed class MeetingsTests
{
    /// <summary>Verlangt für eine Sitzung Titel und Zeitraum.</summary>
    [Fact]
    public async Task CreatingMeetingRequiresTitleAndTimes()
    {
        await using var db = CreateDatabase();
        var controller = CreateController(db, Guid.NewGuid(), Guid.NewGuid());

        var result = await controller.CreateMeeting(new CreateMeetingRequest { Title = " " }, CancellationToken.None);

        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value).Errors;
        Assert.Contains(nameof(CreateMeetingRequest.Title), errors.Keys);
        Assert.Contains(nameof(CreateMeetingRequest.StartsAt), errors.Keys);
        Assert.Contains(nameof(CreateMeetingRequest.EndsAt), errors.Keys);
        Assert.Empty(await db.Meetings.ToListAsync());
    }

    /// <summary>Lehnt ein Sitzungsende vor dem Beginn ab.</summary>
    [Fact]
    public async Task CreatingMeetingRejectsEndBeforeStart()
    {
        await using var db = CreateDatabase();
        var controller = CreateController(db, Guid.NewGuid(), Guid.NewGuid());
        var start = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

        var result = await controller.CreateMeeting(new CreateMeetingRequest
        {
            Title = "Sitzung", StartsAt = start, EndsAt = start.AddMinutes(-1)
        }, CancellationToken.None);

        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value).Errors;
        Assert.Contains(nameof(CreateMeetingRequest.EndsAt), errors.Keys);
        Assert.Empty(await db.Events.ToListAsync());
    }

    /// <summary>Fügt Tagesordnungspunkte hinzu, sortiert sie um, entfernt sie und protokolliert die Änderungen.</summary>
    [Fact]
    public async Task AgendaCanBeAddedReorderedAndRemoved()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var controller = CreateController(db, organizationId, actorId);
        var created = await CreateMeeting(controller);

        await controller.UpdateAgenda(created.MeetingId,
            new UpdateMeetingAgendaRequest { Items = ["Erster Punkt", "Zweiter Punkt", "Dritter Punkt"] }, CancellationToken.None);
        var result = await controller.UpdateAgenda(created.MeetingId,
            new UpdateMeetingAgendaRequest { Items = ["Dritter Punkt", "Erster Punkt"] }, CancellationToken.None);

        var meeting = Assert.IsType<MeetingResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(new[] { "Dritter Punkt", "Erster Punkt" }, meeting.Agenda);
        db.ChangeTracker.Clear();
        var persisted = await new MeetingService(db).GetMeetingAsync(organizationId, created.MeetingId, CancellationToken.None);
        Assert.NotNull(persisted);
        Assert.Equal(new[] { "Dritter Punkt", "Erster Punkt" }, persisted.Agenda);
        var updates = await db.AuditEntries.Where(entry => entry.Action == "MeetingAgendaUpdated").ToListAsync();
        Assert.Equal(2, updates.Count);
        Assert.All(updates, entry => Assert.Equal(actorId, entry.AdministratorId));
    }

    /// <summary>Trennt Organisationen bei Abfragen und Änderungen von Sitzungen und Tagesordnungen.</summary>
    [Fact]
    public async Task MeetingQueriesAndUpdatesCannotCrossOrganizationBoundaries()
    {
        await using var db = CreateDatabase();
        var originalController = CreateController(db, Guid.NewGuid(), Guid.NewGuid());
        var created = await CreateMeeting(originalController);
        var otherController = CreateController(db, Guid.NewGuid(), Guid.NewGuid());

        var read = await otherController.GetMeeting(created.MeetingId, CancellationToken.None);
        var update = await otherController.UpdateAgenda(created.MeetingId,
            new UpdateMeetingAgendaRequest { Items = ["Fremder Punkt"] }, CancellationToken.None);
        var list = await otherController.GetMeetings(cancellationToken: CancellationToken.None);

        Assert.IsType<NotFoundResult>(read.Result);
        Assert.IsType<NotFoundResult>(update.Result);
        var response = Assert.IsType<MeetingListResponse>(Assert.IsType<OkObjectResult>(list.Result).Value);
        Assert.Empty(response.Items);
        Assert.Equal("[]", (await db.Meetings.SingleAsync()).Agenda);
    }

    /// <summary>Lässt eine ungültige Tagesordnung die gespeicherte Sitzung nicht verändern.</summary>
    [Fact]
    public async Task InvalidAgendaDoesNotChangeTheStoredMeeting()
    {
        await using var db = CreateDatabase();
        var controller = CreateController(db, Guid.NewGuid(), Guid.NewGuid());
        var created = await CreateMeeting(controller);

        var result = await controller.UpdateAgenda(created.MeetingId,
            new UpdateMeetingAgendaRequest { Items = ["  "] }, CancellationToken.None);

        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value).Errors;
        Assert.Contains(nameof(UpdateMeetingAgendaRequest.Items), errors.Keys);
        Assert.Equal("[]", (await db.Meetings.SingleAsync()).Agenda);
    }

    /// <summary>Verbirgt Tagesordnung und Protokoll vor der Veröffentlichung und protokolliert die Freigabe.</summary>
    [Fact]
    public async Task UnpublishedAgendaIsHiddenFromMembersAndPublicationIsAudited()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        db.MemberAccounts.Add(new MemberAccount { MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "m@example.invalid", NormalizedEmail = "M@EXAMPLE.INVALID" });
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);
        var created = await CreateMeeting(controller);
        await controller.UpdateAgenda(created.MeetingId, new UpdateMeetingAgendaRequest { Items = ["Begrüßung", "Kassenbericht"] }, CancellationToken.None);
        var service = new MeetingService(db);
        Assert.Empty(await service.GetPublishedMeetingsForMemberAsync(accountId, CancellationToken.None));

        var published = await controller.UpdateMeeting(created.MeetingId, new UpdateMeetingRequest
        {
            Status = "Published", Minutes = "Die Sitzung wurde eröffnet."
        }, CancellationToken.None);
        var response = Assert.IsType<MeetingResponse>(Assert.IsType<OkObjectResult>(published.Result).Value);
        Assert.NotNull(response.PublishedAt);
        Assert.Equal("Die Sitzung wurde eröffnet.", response.Minutes);

        var visible = await service.GetPublishedMeetingsForMemberAsync(accountId, CancellationToken.None);
        var memberMeeting = Assert.Single(visible);
        Assert.Equal(new[] { "Begrüßung", "Kassenbericht" }, memberMeeting.Agenda);
        Assert.Equal("Die Sitzung wurde eröffnet.", memberMeeting.Minutes);
        var audit = await db.AuditEntries.SingleAsync(entry => entry.Action == "MeetingPublished");
        Assert.Equal(actorId, audit.AdministratorId);
        Assert.Equal(created.MeetingId, audit.EntityId);
        Assert.True(DateTimeOffset.UtcNow - audit.OccurredAt < TimeSpan.FromMinutes(1));
    }

    /// <summary>Speichert Beschlüsse mit Text und Ergebnis und ordnet sie der Sitzung zu.</summary>
    [Fact]
    public async Task ResolutionsAreStoredSeparatelyAndPublishedWithTextAndResult()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var controller = CreateController(db, organizationId, actorId);
        var created = await CreateMeeting(controller);
        await controller.UpdateMeeting(created.MeetingId, new UpdateMeetingRequest { Minutes = "Entwurf des Protokolls" }, CancellationToken.None);

        var resolutionResult = await controller.CreateResolution(created.MeetingId,
            new ResolutionRequest { Text = "Der Beitrag bleibt unverändert.", Result = "Angenommen", DecidedAt = new DateTimeOffset(2027, 1, 1, 10, 30, 0, TimeSpan.Zero) },
            CancellationToken.None);
        var resolution = Assert.IsType<ResolutionResponse>(Assert.IsType<CreatedAtActionResult>(resolutionResult.Result).Value);
        Assert.Equal(created.MeetingId, resolution.MeetingId);
        Assert.Equal("Der Beitrag bleibt unverändert.", resolution.Text);
        Assert.Equal("Angenommen", resolution.Result);

        var draft = await controller.GetMeeting(created.MeetingId, CancellationToken.None);
        var draftResponse = Assert.IsType<MeetingResponse>(Assert.IsType<OkObjectResult>(draft.Result).Value);
        Assert.Equal("Draft", draftResponse.Status);
        Assert.Equal("Entwurf des Protokolls", draftResponse.Minutes);
        Assert.Single(draftResponse.Resolutions);

        var updated = await controller.UpdateResolution(created.MeetingId, resolution.ResolutionId,
            new ResolutionRequest { Result = "Einstimmig angenommen" }, CancellationToken.None);
        Assert.Equal("Einstimmig angenommen", Assert.IsType<ResolutionResponse>(Assert.IsType<OkObjectResult>(updated.Result).Value).Result);

        await controller.UpdateMeeting(created.MeetingId, new UpdateMeetingRequest { Status = "Published" }, CancellationToken.None);
        var published = Assert.IsType<MeetingResponse>(Assert.IsType<OkObjectResult>(
            (await controller.GetMeeting(created.MeetingId, CancellationToken.None)).Result).Value);
        Assert.Equal("Published", published.Status);
        var publishedResolution = Assert.Single(published.Resolutions);
        Assert.Equal("Der Beitrag bleibt unverändert.", publishedResolution.Text);
        Assert.Equal("Einstimmig angenommen", publishedResolution.Result);
        Assert.Contains(await db.AuditEntries.ToListAsync(), entry => entry.Action == "ResolutionRecorded" && entry.AdministratorId == actorId);

        var deleted = await controller.DeleteResolution(created.MeetingId, resolution.ResolutionId, CancellationToken.None);
        Assert.IsType<NoContentResult>(deleted);
        var resolutions = await controller.GetResolutions(created.MeetingId, CancellationToken.None);
        Assert.Empty(Assert.IsType<List<ResolutionResponse>>(Assert.IsType<OkObjectResult>(resolutions.Result).Value));
    }

    /// <summary>Gewährt Anlagenzugriff nur für veröffentlichte Sitzungen der richtigen Zielgruppe.</summary>
    [Fact]
    public async Task MeetingAttachmentsRequirePublishedMeetingAndReleasedTargetGroup()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var allowedGroup = Guid.NewGuid(); var otherGroup = Guid.NewGuid();
        var allowedMember = Guid.NewGuid(); var otherMember = Guid.NewGuid();
        var allowedAccount = Guid.NewGuid(); var otherAccount = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Members.AddRange(
            new Member { MemberId = allowedMember, OrganizationId = organizationId, MemberType = "Person", Status = "Active" },
            new Member { MemberId = otherMember, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        db.MemberAccounts.AddRange(
            new MemberAccount { MemberAccountId = allowedAccount, OrganizationId = organizationId, MemberId = allowedMember,
                Email = "a@example.invalid", NormalizedEmail = "A@EXAMPLE.INVALID" },
            new MemberAccount { MemberAccountId = otherAccount, OrganizationId = organizationId, MemberId = otherMember,
                Email = "b@example.invalid", NormalizedEmail = "B@EXAMPLE.INVALID" });
        db.Groups.AddRange(
            new Group { GroupId = allowedGroup, OrganizationId = organizationId, Name = "Vorstand" },
            new Group { GroupId = otherGroup, OrganizationId = organizationId, Name = "Sport" });
        db.GroupAssignments.AddRange(
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                GroupId = allowedGroup, MemberId = allowedMember, ValidFrom = new DateOnly(2020, 1, 1) },
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                GroupId = otherGroup, MemberId = otherMember, ValidFrom = new DateOnly(2020, 1, 1) });
        await db.SaveChangesAsync();

        var controller = CreateController(db, organizationId, actorId);
        var createdResult = await controller.CreateMeeting(new CreateMeetingRequest
        {
            Title = "Vorstandssitzung",
            StartsAt = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero),
            EndsAt = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero),
            Visibility = "Group",
            TargetGroupIds = [allowedGroup]
        }, CancellationToken.None);
        var created = Assert.IsType<MeetingResponse>(Assert.IsType<CreatedAtActionResult>(createdResult.Result).Value);
        var data = "Protokollanlage"u8.ToArray();
        var upload = await new MeetingService(db).AddAttachmentAsync(organizationId, actorId, created.MeetingId,
            "anlage.txt", "text/plain", data, CancellationToken.None);
        Assert.NotNull(upload);
        var service = new MeetingService(db);

        Assert.Null(await service.GetMemberAttachmentAsync(allowedAccount, created.MeetingId, upload!.MeetingAttachmentId, CancellationToken.None));
        await controller.UpdateMeeting(created.MeetingId, new UpdateMeetingRequest { Status = "Published" }, CancellationToken.None);
        var allowed = await service.GetMemberAttachmentAsync(allowedAccount, created.MeetingId, upload.MeetingAttachmentId, CancellationToken.None);
        Assert.NotNull(allowed);
        Assert.Equal(data, allowed!.Data);
        Assert.Null(await service.GetMemberAttachmentAsync(otherAccount, created.MeetingId, upload.MeetingAttachmentId, CancellationToken.None));
        Assert.Null(await service.GetAttachmentAsync(Guid.NewGuid(), created.MeetingId, upload.MeetingAttachmentId, CancellationToken.None));

        Assert.True(await controller.DeleteAttachment(created.MeetingId, upload.MeetingAttachmentId, CancellationToken.None) is NoContentResult);
        Assert.Null(await service.GetMemberAttachmentAsync(allowedAccount, created.MeetingId, upload.MeetingAttachmentId, CancellationToken.None));
    }

    /// <summary>Erhält Protokoll und Beschlusszuordnung beim Umsortieren und schützt dokumentierte Punkte.</summary>
    [Fact]
    public async Task AgendaItemIdsPreserveDocumentationWhenReorderedAndProtectRemoval()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var controller = CreateController(db, organizationId, actorId);
        var created = await CreateMeeting(controller);
        var agenda = await Agenda(controller, created.MeetingId, "Begrüßung", "Kassenbericht");
        var first = agenda[0]; var second = agenda[1];

        var saved = await controller.UpdateMinutes(created.MeetingId, new UpdateMeetingMinutesRequest
        {
            Minutes = "Allgemeiner Hinweis",
            Items = [new() { AgendaItemId = first, Minutes = "Text Begrüßung" }, new() { AgendaItemId = second, Minutes = "Text Kasse" }],
            Resolutions = [new() { AgendaItemId = first, Text = "Beschluss zur Begrüßung", Result = "Angenommen" }]
        }, CancellationToken.None);
        var savedResponse = Assert.IsType<MeetingResponse>(Assert.IsType<OkObjectResult>(saved.Result).Value);
        Assert.Equal(first, savedResponse.Resolutions.Single().AgendaItemId);

        var reordered = await controller.UpdateAgenda(created.MeetingId, new UpdateMeetingAgendaRequest
        {
            Entries = [new() { AgendaItemId = second, Title = "Kassenbericht" }, new() { AgendaItemId = first, Title = "Begrüßung" }]
        }, CancellationToken.None);
        var reorderedResponse = Assert.IsType<MeetingResponse>(Assert.IsType<OkObjectResult>(reordered.Result).Value);
        Assert.Equal(new[] { second, first }, reorderedResponse.AgendaItems!.Select(item => item.AgendaItemId));
        Assert.Equal("Text Kasse", reorderedResponse.AgendaItems![0].Minutes);
        Assert.Equal("Text Begrüßung", reorderedResponse.AgendaItems![1].Minutes);
        Assert.Equal(first, reorderedResponse.Resolutions.Single().AgendaItemId);

        var removal = await controller.UpdateAgenda(created.MeetingId, new UpdateMeetingAgendaRequest
        {
            Entries = [new() { AgendaItemId = second, Title = "Kassenbericht" }]
        }, CancellationToken.None);
        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(removal.Result).Value).Errors;
        Assert.Contains("Begrüßung", Assert.Single(errors).Value.Single());
        db.ChangeTracker.Clear();
        var persisted = await new MeetingService(db).GetMeetingAsync(organizationId, created.MeetingId, CancellationToken.None);
        Assert.Equal(2, persisted!.AgendaItems!.Count);
        Assert.Single(persisted.Resolutions);
    }

    /// <summary>Speichert Protokoll und Beschlüsse nur gemeinsam gültig und weist fremde Tagesordnungspunkte zurück.</summary>
    [Fact]
    public async Task MinutesAreSavedTogetherAndRejectInvalidOrForeignItemsWithoutChanges()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var controller = CreateController(db, organizationId, actorId);
        var firstMeeting = await CreateMeeting(controller);
        var secondMeeting = await CreateMeeting(controller);
        var firstAgenda = await Agenda(controller, firstMeeting.MeetingId, "Punkt A", "Punkt B");
        var foreignAgenda = await Agenda(controller, secondMeeting.MeetingId, "Fremder Punkt");

        var valid = await controller.UpdateMinutes(firstMeeting.MeetingId, new UpdateMeetingMinutesRequest
        {
            Minutes = "Allgemein gespeichert",
            Items = [new() { AgendaItemId = firstAgenda[0], Minutes = "Abschnitt A" }],
            Resolutions = [new() { AgendaItemId = firstAgenda[0], Text = "Erster Beschluss", Result = "Angenommen" }]
        }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(valid.Result);

        var invalid = await controller.UpdateMinutes(firstMeeting.MeetingId, new UpdateMeetingMinutesRequest
        {
            Minutes = "Darf nicht gespeichert werden",
            Items = [new() { AgendaItemId = firstAgenda[0], Minutes = "Geänderter Abschnitt" }],
            Resolutions = [new() { AgendaItemId = firstAgenda[0], Text = "Ungültiger Beschluss", Result = " " }]
        }, CancellationToken.None);
        var invalidErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value).Errors;
        Assert.Contains("resolutions[0].result", invalidErrors.Keys);

        var foreign = await controller.UpdateMinutes(firstMeeting.MeetingId, new UpdateMeetingMinutesRequest
        {
            Minutes = "Auch nicht speichern",
            Items = [new() { AgendaItemId = foreignAgenda[0], Minutes = "Fremd" }],
            Resolutions = []
        }, CancellationToken.None);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(foreign.Result).Value);

        db.ChangeTracker.Clear();
        var persisted = await new MeetingService(db).GetMeetingAsync(organizationId, firstMeeting.MeetingId, CancellationToken.None);
        Assert.Equal("Allgemein gespeichert", persisted!.Minutes);
        Assert.Equal("Abschnitt A", persisted.AgendaItems!.Single(item => item.AgendaItemId == firstAgenda[0]).Minutes);
        Assert.Equal("Erster Beschluss", persisted.Resolutions.Single().Text);
        var audits = await db.AuditEntries.Where(entry => entry.Action == "ResolutionRecorded").ToListAsync();
        Assert.Single(audits);
    }

    /// <summary>Schreibt ausschließlich Spalten der historischen Termintabelle vor den späteren Migrationen.</summary>
    private static async Task InsertLegacyEvent(WeVereinDbContext db, Guid organizationId, Guid eventId, DateTimeOffset start, DateTimeOffset end)
    {
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlAsync($"INSERT INTO Events (OrganizationId, EventId, Title, StartsAt, EndsAt) VALUES ({organizationId}, {eventId}, 'Vorstandssitzung', {start.UtcTicks}, {end.UtcTicks})");
    }

    /// <summary>Übernimmt veraltete Tagesordnungseinträge bei der Migration als geordnete Punkte mit Kennungen.</summary>
    [Fact]
    public async Task MigrationBackfillsLegacyAgendaIntoStableAgendaItems()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options;
        await using var db = new WeVereinDbContext(options);
        await db.Database.GetService<IMigrator>().MigrateAsync("20261227132654_AddMemberHonorComment");
        var organizationId = Guid.NewGuid(); var eventId = Guid.NewGuid(); var meetingId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        await InsertLegacyEvent(db, organizationId, eventId, new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero), new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));
        db.Meetings.Add(new Meeting
        {
            MeetingId = meetingId, OrganizationId = organizationId, EventId = eventId,
            Agenda = "[\"Begrüßung\",\"Kassenbericht\"]", Status = "Draft"
        });
        await db.SaveChangesAsync();

        await db.Database.GetService<IMigrator>().MigrateAsync();
        db.ChangeTracker.Clear();
        var items = await db.MeetingAgendaItems.Where(item => item.MeetingId == meetingId)
            .OrderBy(item => item.SortOrder).ToListAsync();
        Assert.Equal(new[] { "Begrüßung", "Kassenbericht" }, items.Select(item => item.Title));
        Assert.Equal(new[] { 0, 1 }, items.Select(item => item.SortOrder));
        Assert.All(items, item => Assert.Equal(organizationId, item.OrganizationId));
        Assert.Equal(2, items.Select(item => item.AgendaItemId).Distinct().Count());
    }

    /// <summary>Prüft, dass nach der Migration übernommene Tagesordnungspunkte mit gültigen Kennungen entfernbar sind.</summary>
    [Fact]
    public async Task MigratedLegacyAgendaItemsCanBeRemoved()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options;
        await using var db = new WeVereinDbContext(options);
        await db.Database.GetService<IMigrator>().MigrateAsync("20261227132654_AddMemberHonorComment");
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var meetingId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin", NormalizedUserName = "ADMIN" });
        await InsertLegacyEvent(db, organizationId, eventId, new(2027, 1, 11, 18, 30, 0, TimeSpan.Zero), new(2027, 1, 11, 20, 39, 0, TimeSpan.Zero));
        db.Meetings.Add(new Meeting
        {
            MeetingId = meetingId, OrganizationId = organizationId, EventId = eventId,
            Agenda = "[\"1\",\"DFBNet\",\"Mitglieder APP\"]", Status = "Draft"
        });
        await db.SaveChangesAsync();

        await db.Database.GetService<IMigrator>().MigrateAsync();
        db.ChangeTracker.Clear();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT AgendaItemId FROM MeetingAgendaItems";
            await using var reader = await command.ExecuteReaderAsync();
            var storedIds = new List<string>();
            while (await reader.ReadAsync()) storedIds.Add(reader.GetString(0));
            Assert.Equal(3, storedIds.Count);
            Assert.All(storedIds, id => Assert.Equal(id.ToUpperInvariant(), id));
        }
        var migrated = await db.MeetingAgendaItems.Where(item => item.MeetingId == meetingId)
            .OrderBy(item => item.SortOrder).ToListAsync();

        var service = new MeetingService(db);
        var entries = migrated.Skip(1)
            .Select(item => new MeetingAgendaEntryRequest { AgendaItemId = item.AgendaItemId, Title = item.Title }).ToList();
        var updated = await service.UpdateAgendaAsync(organizationId, actorId, meetingId, entries, CancellationToken.None);

        Assert.NotNull(updated);
        Assert.Equal(new[] { "DFBNet", "Mitglieder APP" }, updated!.AgendaItems!.Select(item => item.Title));
        Assert.Equal(new[] { 0, 1 }, updated.AgendaItems!.Select(item => item.SortOrder));
        Assert.Equal(new[] { migrated[1].AgendaItemId, migrated[2].AgendaItemId },
            updated.AgendaItems!.Select(item => item.AgendaItemId));
    }

    /// <summary>Löscht eine Entwurfssitzung nach Bestätigung samt Unterlagen und verknüpftem Termin und protokolliert das Löschen.</summary>
    [Fact]
    public async Task DeletingDraftMeetingRequiresConfirmationRemovesRelatedDataAndAudit()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid(); var deviceId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "m@example.invalid", NormalizedEmail = "M@EXAMPLE.INVALID"
        });
        db.PushDevices.Add(new PushDevice
        {
            PushDeviceId = deviceId, OrganizationId = organizationId, MemberAccountId = accountId,
            Label = "Gerät", EndpointHash = "hash", ProtectedSubscription = "protected"
        });
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);
        var created = await CreateMeeting(controller);
        await Agenda(controller, created.MeetingId, "Begrüßung");
        Assert.IsType<CreatedAtActionResult>((await controller.CreateResolution(created.MeetingId,
            new ResolutionRequest { Text = "Beschluss", Result = "Angenommen" }, CancellationToken.None)).Result);
        var service = new MeetingService(db);
        Assert.NotNull(await service.AddAttachmentAsync(organizationId, actorId, created.MeetingId,
            "anlage.txt", "text/plain", "Inhalt"u8.ToArray(), CancellationToken.None));
        var invitation = new EventInvitation
        {
            EventInvitationId = Guid.NewGuid(), OrganizationId = organizationId, EventId = created.EventId,
            RequestedBy = actorId, InvitedAt = DateTimeOffset.UtcNow, RecipientCount = 1, Status = "Sent"
        };
        var notice = new EventNotice
        {
            EventNoticeId = Guid.NewGuid(), OrganizationId = organizationId, MemberAccountId = accountId,
            EventId = created.EventId, EventKey = Guid.NewGuid(), Kind = "Changed", Changes = "Ort",
            CreatedAt = DateTimeOffset.UtcNow, ShowInInbox = true, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
        };
        db.EventParticipations.Add(new EventParticipation
        {
            EventParticipationId = Guid.NewGuid(), OrganizationId = organizationId, EventId = created.EventId,
            MemberId = memberId, Status = "Confirmed", RespondedAt = DateTimeOffset.UtcNow
        });
        db.EventInvitations.Add(invitation);
        db.EventInvitationRecipients.Add(new EventInvitationRecipient
        {
            EventInvitationId = invitation.EventInvitationId, OrganizationId = organizationId, MemberId = memberId
        });
        db.EventNotices.Add(notice);
        db.PushDeliveries.Add(new PushDelivery
        {
            PushDeliveryId = Guid.NewGuid(), EventNoticeId = notice.EventNoticeId, PushDeviceId = deviceId,
            Status = "Pending", NextAttemptAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DeleteMeetingAsync(organizationId, actorId, created.MeetingId, false, CancellationToken.None));
        Assert.True(await service.DeleteMeetingAsync(organizationId, actorId, created.MeetingId, true, CancellationToken.None));

        Assert.Null(await db.Meetings.FindAsync(created.MeetingId));
        Assert.Null(await db.Events.FindAsync(created.EventId));
        Assert.Empty(await db.MeetingAgendaItems.ToListAsync());
        Assert.Empty(await db.Resolutions.ToListAsync());
        Assert.Empty(await db.MeetingAttachments.ToListAsync());
        Assert.Empty(await db.EventParticipations.ToListAsync());
        Assert.Empty(await db.EventInvitations.ToListAsync());
        Assert.Empty(await db.EventInvitationRecipients.ToListAsync());
        Assert.Empty(await db.EventNotices.ToListAsync());
        Assert.Empty(await db.PushDeliveries.ToListAsync());
        var audit = Assert.Single(await db.AuditEntries.Where(item => item.Action == "MeetingDeleted").ToListAsync());
        Assert.Equal((organizationId, actorId, created.MeetingId), (audit.OrganizationId, audit.AdministratorId, audit.EntityId));
        Assert.False(await service.DeleteMeetingAsync(organizationId, actorId, created.MeetingId, true, CancellationToken.None));
        Assert.False(await service.DeleteMeetingAsync(Guid.NewGuid(), actorId, Guid.NewGuid(), true, CancellationToken.None));
    }

    /// <summary>Weist veröffentlichte und archivierte Sitzungen beim Löschen ab und bildet die Controller-Antworten ab.</summary>
    [Fact]
    public async Task DeleteMeetingRejectsPublishedOrArchivedAndMapsResponses()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var controller = CreateController(db, organizationId, actorId);
        var published = await CreateMeeting(controller);
        Assert.IsType<BadRequestObjectResult>(await controller.DeleteMeeting(published.MeetingId, false, CancellationToken.None));
        Assert.IsType<OkObjectResult>((await controller.UpdateMeeting(published.MeetingId,
            new UpdateMeetingRequest { Status = "Published" }, CancellationToken.None)).Result);
        var conflict = Assert.IsType<ConflictObjectResult>(await controller.DeleteMeeting(published.MeetingId, true, CancellationToken.None));
        Assert.Contains("veröffentlicht", Assert.IsType<ProblemDetails>(conflict.Value).Title);
        Assert.IsType<OkObjectResult>((await controller.UpdateMeeting(published.MeetingId,
            new UpdateMeetingRequest { Status = "Archived" }, CancellationToken.None)).Result);
        Assert.IsType<ConflictObjectResult>(await controller.DeleteMeeting(published.MeetingId, true, CancellationToken.None));
        Assert.NotNull(await db.Meetings.FindAsync(published.MeetingId));
        Assert.NotNull(await db.Events.FindAsync(published.EventId));
        Assert.IsType<NotFoundResult>(await controller.DeleteMeeting(Guid.NewGuid(), true, CancellationToken.None));

        var draft = await CreateMeeting(controller);
        var foreignController = CreateController(db, Guid.NewGuid(), Guid.NewGuid());
        Assert.IsType<NotFoundResult>(await foreignController.DeleteMeeting(draft.MeetingId, true, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.DeleteMeeting(draft.MeetingId, true, CancellationToken.None));
    }

    /// <summary>Löscht eine Entwurfssitzung auch in SQLite mit aktivierten Fremdschlüsseln samt Unterlagen und Termin.</summary>
    [Fact]
    public async Task DeletingDraftMeetingWorksWithSqliteForeignKeys()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options;
        await using var db = new WeVereinDbContext(options);
        await db.Database.GetService<IMigrator>().MigrateAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin", NormalizedUserName = "ADMIN",
            Email = "admin@example.invalid", NormalizedEmail = "ADMIN@EXAMPLE.INVALID", EmailConfirmed = true, Status = "Active"
        });
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);
        var created = await CreateMeeting(controller);
        await Agenda(controller, created.MeetingId, "Begrüßung");
        Assert.IsType<CreatedAtActionResult>((await controller.CreateResolution(created.MeetingId,
            new ResolutionRequest { Text = "Beschluss", Result = "Angenommen" }, CancellationToken.None)).Result);
        Assert.NotNull(await new MeetingService(db).AddAttachmentAsync(organizationId, actorId, created.MeetingId,
            "anlage.txt", "text/plain", "Inhalt"u8.ToArray(), CancellationToken.None));

        Assert.IsType<NoContentResult>(await controller.DeleteMeeting(created.MeetingId, true, CancellationToken.None));

        Assert.Empty(await db.Meetings.AsNoTracking().ToListAsync());
        Assert.Empty(await db.Events.AsNoTracking().ToListAsync());
        Assert.Empty(await db.MeetingAgendaItems.AsNoTracking().ToListAsync());
        Assert.Empty(await db.Resolutions.AsNoTracking().ToListAsync());
        Assert.Empty(await db.MeetingAttachments.AsNoTracking().ToListAsync());
    }

    /// <summary>Erzeugt ein PDF mit Kopf, Tagesordnung, Protokoll, Beschlüssen und Seitenzahlen aus dem gespeicherten Stand.</summary>
    [Fact]
    public async Task MeetingPdfContainsSavedProtocolAndResolutionsAcrossPages()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);
        var created = await CreateMeeting(controller);
        var agenda = await Agenda(controller, created.MeetingId, "Begrüßung", "Kassenbericht");
        var longText = string.Concat(Enumerable.Repeat("Die Verwaltung erläutert den Haushaltsplan und beantwortet Rückfragen. ", 65));
        var saved = await controller.UpdateMinutes(created.MeetingId, new UpdateMeetingMinutesRequest
        {
            Minutes = "Allgemeiner Hinweis zur Sitzung.",
            Items = [new() { AgendaItemId = agenda[0], Minutes = longText }, new() { AgendaItemId = agenda[1], Minutes = "Der Kassenbericht wird erläutert." }],
            Resolutions = [new() { AgendaItemId = agenda[1], Text = "Der Haushalt wird angenommen.", Result = "Einstimmig" }]
        }, CancellationToken.None);
        Assert.IsType<OkObjectResult>(saved.Result);

        var result = await controller.GetPdf(created.MeetingId, CancellationToken.None);
        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal("protokoll-vorstandssitzung.pdf", file.FileDownloadName);
        var content = System.Text.Encoding.Latin1.GetString(file.FileContents);
        Assert.StartsWith("%PDF-1.4", content);
        Assert.Contains("Vorstandssitzung", content);
        Assert.Contains("TOP 1", content);
        Assert.Contains("Beschluss", content);
        Assert.Contains("Ergebnis: Einstimmig", content);
        Assert.Contains("Seite 1 von 2", content);
        Assert.Contains("Seite 2 von 2", content);
        Assert.EndsWith("%%EOF\n", content);
        Assert.Null(await new MeetingService(db).GetMeetingPdfAsync(Guid.NewGuid(), created.MeetingId, CancellationToken.None));
    }

    private static async Task<Guid[]> Agenda(MeetingsController controller, Guid meetingId, params string[] titles)
    {
        var result = await controller.UpdateAgenda(meetingId, new UpdateMeetingAgendaRequest
        {
            Entries = titles.Select(title => new MeetingAgendaEntryRequest { Title = title }).ToList()
        }, CancellationToken.None);
        var response = Assert.IsType<MeetingResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        return response.AgendaItems!.Select(item => item.AgendaItemId).ToArray();
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static MeetingsController CreateController(WeVereinDbContext db, Guid organizationId, Guid actorId)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim("organization_id", organizationId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, actorId.ToString())
        ], "test");
        return new MeetingsController(new MeetingService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
    }

    private static async Task<MeetingResponse> CreateMeeting(MeetingsController controller)
    {
        var result = await controller.CreateMeeting(new CreateMeetingRequest
        {
            Title = "Vorstandssitzung",
            StartsAt = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero),
            EndsAt = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero)
        }, CancellationToken.None);
        return Assert.IsType<MeetingResponse>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
    }
}
