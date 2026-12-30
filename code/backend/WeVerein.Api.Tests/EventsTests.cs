using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Termine, Sichtbarkeit, Orte, Kapazität, Teilnahmen und Protokollierung.</summary>
public sealed class EventsTests
{
    /// <summary>Verlangt Titel, Start und Ende und lehnt ein Ende vor dem Start ab.</summary>
    [Fact]
    public async Task CreatingEventRequiresTitleTimesAndValidRange()
    {
        await using var db = CreateDatabase();
        var controller = CreateEventsController(db, Guid.NewGuid(), Guid.NewGuid());

        var missing = await controller.CreateEvent(new EventRequest(" ", null, null), CancellationToken.None);
        var missingErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(missing.Result).Value).Errors;
        Assert.Contains(nameof(EventRequest.Title), missingErrors.Keys);
        Assert.Contains(nameof(EventRequest.StartsAt), missingErrors.Keys);
        Assert.Contains(nameof(EventRequest.EndsAt), missingErrors.Keys);

        var start = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var invalidRange = await controller.CreateEvent(new EventRequest("Termin", start, start.AddMinutes(-1)), CancellationToken.None);
        var rangeErrors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalidRange.Result).Value).Errors;
        Assert.Contains(nameof(EventRequest.EndsAt), rangeErrors.Keys);
        Assert.Empty(await db.Events.ToListAsync());
    }

    /// <summary>Verknüpft Ort und Kapazität und protokolliert spätere Änderungen nachvollziehbar.</summary>
    [Fact]
    public async Task EventLinksLocationAndCapacityAndAuditsUpdates()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var locationService = new EventService(db);
        var location = await locationService.CreateLocationAsync(organizationId, actorId,
            new LocationRequest { Name = "Vereinsheim", Address = "Hauptstraße 1", Capacity = 80 }, CancellationToken.None);
        var controller = CreateEventsController(db, organizationId, actorId);
        var start = new DateTimeOffset(2027, 2, 1, 18, 0, 0, TimeSpan.Zero);
        var created = await controller.CreateEvent(new EventRequest("Jahresempfang", start, start.AddHours(2))
        {
            Description = "Mitglieder willkommen", LocationId = location.LocationId, Capacity = 50
        }, CancellationToken.None);
        var response = Assert.IsType<EventResponse>(Assert.IsType<CreatedAtActionResult>(created.Result).Value);
        Assert.Equal("Vereinsheim", response.LocationName);
        Assert.Equal(50, response.Capacity);
        Assert.Equal("Internal", response.Visibility);

        var updated = await controller.UpdateEvent(response.EventId, new EventRequest("Jahresempfang 2027", start, start.AddHours(3))
        {
            Description = "Neue Beschreibung", LocationId = location.LocationId, Capacity = 60, Visibility = "Public"
        }, CancellationToken.None);
        var updatedResponse = Assert.IsType<EventResponse>(Assert.IsType<OkObjectResult>(updated.Result).Value);
        Assert.Equal("Jahresempfang 2027", updatedResponse.Title);
        Assert.Equal(60, updatedResponse.Capacity);
        Assert.Equal("Public", updatedResponse.Visibility);

        var audits = await db.AuditEntries.Where(entry => entry.OrganizationId == organizationId && entry.EntityType == "Event").ToListAsync();
        Assert.Contains(audits, entry => entry.Action == "EventCreated" && entry.AdministratorId == actorId);
        var updateAudit = Assert.Single(audits, entry => entry.Action == "EventUpdated");
        Assert.Equal(actorId, updateAudit.AdministratorId);
        Assert.Contains("Title", updateAudit.ChangeSummary);
        Assert.Contains("Capacity", updateAudit.ChangeSummary);
        Assert.Contains("Visibility", updateAudit.ChangeSummary);

        var matched = await locationService.CreateEventAsync(organizationId, actorId,
            new EventRequest("Vereinsabend", start.AddDays(1), start.AddDays(1).AddHours(1)) { LocationName = "vereinsheim" },
            CancellationToken.None);
        Assert.Equal(location.LocationId, matched.LocationId);
        Assert.Equal("Vereinsheim", matched.LocationName);
        var overridden = await locationService.CreateEventAsync(organizationId, actorId,
            new EventRequest("Sommerfest", start.AddDays(2), start.AddDays(2).AddHours(1)) { LocationName = "Festwiese am See" },
            CancellationToken.None);
        Assert.Null(overridden.LocationId);
        Assert.Equal("Festwiese am See", overridden.LocationName);
    }

    /// <summary>Begrenzt die Mitgliederansicht auf öffentliche, interne und zugeordnete Gruppenereignisse.</summary>
    [Fact]
    public async Task EventVisibilityRestrictsMemberEventsByTargetGroup()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid();
        var allowedGroup = Guid.NewGuid(); var foreignGroup = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        db.MemberAccounts.Add(new MemberAccount { MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "m@example.invalid", NormalizedEmail = "M@EXAMPLE.INVALID" });
        db.Groups.AddRange(
            new Group { GroupId = allowedGroup, OrganizationId = organizationId, Name = "Tennis" },
            new Group { GroupId = foreignGroup, OrganizationId = organizationId, Name = "Fußball" });
        db.GroupAssignments.Add(new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            GroupId = allowedGroup, MemberId = memberId, ValidFrom = new DateOnly(2020, 1, 1) });
        await db.SaveChangesAsync();
        var service = new EventService(db);
        var start = new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);
        var publicEvent = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Öffentlich", start, start.AddHours(1)) { Visibility = "Public" }, CancellationToken.None);
        await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Intern", start.AddHours(2), start.AddHours(3)), CancellationToken.None);
        await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Tennis intern", start.AddHours(4), start.AddHours(5)) { Visibility = "Group", TargetGroupIds = [allowedGroup] }, CancellationToken.None);
        var hidden = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Fußball intern", start.AddHours(6), start.AddHours(7)) { Visibility = "Group", TargetGroupIds = [foreignGroup] }, CancellationToken.None);

        var visible = await service.GetMemberEventsAsync(accountId, CancellationToken.None);
        Assert.Equal(3, visible.Count);
        Assert.Contains(visible, item => item.Title == "Öffentlich");
        Assert.Contains(visible, item => item.Title == "Intern");
        Assert.Contains(visible, item => item.Title == "Tennis intern");
        Assert.DoesNotContain(visible, item => item.EventId == hidden.EventId);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.RespondToEventAsync(accountId, hidden.EventId, "Confirmed", CancellationToken.None));

        var responded = await service.RespondToEventAsync(accountId, publicEvent.EventId, "Confirmed", CancellationToken.None);
        Assert.Equal("Confirmed", responded.MyStatus);
        Assert.Equal("Public", responded.Visibility);
    }

    /// <summary>Speichert je Mitglied und Termin eine Antwort, prüft Kapazität und filtert die Übersicht.</summary>
    [Fact]
    public async Task ParticipationIsUpsertedCapacityEnforcedAndFilterable()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var firstMember = Guid.NewGuid(); var secondMember = Guid.NewGuid();
        db.Members.AddRange(
            new Member { MemberId = firstMember, OrganizationId = organizationId, MemberType = "Person", Status = "Active", FirstName = "Ada", LastName = "Lovelace" },
            new Member { MemberId = secondMember, OrganizationId = organizationId, MemberType = "Person", Status = "Active", FirstName = "Grace", LastName = "Hopper" });
        await db.SaveChangesAsync();
        var service = new EventService(db);
        var start = new DateTimeOffset(2027, 4, 1, 18, 0, 0, TimeSpan.Zero);
        var created = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Workshop", start, start.AddHours(2)) { Capacity = 1 }, CancellationToken.None);

        await service.SaveParticipationAsync(organizationId, created.EventId, firstMember, "Confirmed", actorId, CancellationToken.None);
        await Assert.ThrowsAsync<EventConflictException>(() =>
            service.SaveParticipationAsync(organizationId, created.EventId, secondMember, "Confirmed", actorId, CancellationToken.None));
        await service.SaveParticipationAsync(organizationId, created.EventId, secondMember, "Declined", actorId, CancellationToken.None);

        var all = await service.GetParticipationsAsync(organizationId, created.EventId, null, CancellationToken.None);
        Assert.NotNull(all);
        Assert.Equal(1, all!.ConfirmedCount);
        Assert.Equal(1, all.DeclinedCount);
        Assert.Equal(2, all.Items.Count);
        var declined = await service.GetParticipationsAsync(organizationId, created.EventId, "Declined", CancellationToken.None);
        var declinedItem = Assert.Single(declined!.Items);
        Assert.Equal(secondMember, declinedItem.MemberId);
        Assert.Equal("Grace Hopper", declinedItem.MemberName);

        await service.SaveParticipationAsync(organizationId, created.EventId, firstMember, "Declined", actorId, CancellationToken.None);
        var secondAnswer = await service.SaveParticipationAsync(organizationId, created.EventId, secondMember, "Confirmed", actorId, CancellationToken.None);
        Assert.Equal("Confirmed", secondAnswer.Status);
        Assert.Equal(2, await db.EventParticipations.CountAsync());
        Assert.Single(await db.EventParticipations.Where(item => item.MemberId == firstMember).ToListAsync());
        Assert.Contains(await db.AuditEntries.Where(item => item.Action == "ParticipationChanged").ToListAsync(),
            entry => entry.AdministratorId == actorId && entry.EntityId == created.EventId);
    }

    /// <summary>Liefert die Zeitzone der Organisation für die Terminanzeige mit.</summary>
    [Fact]
    public async Task EventListReturnsOrganizationTimeZone()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        await db.SaveChangesAsync();
        var service = new EventService(db);
        var start = new DateTimeOffset(2027, 6, 1, 18, 0, 0, TimeSpan.Zero);
        await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Zeitzonentermin", start, start.AddHours(1)), CancellationToken.None);
        var list = await service.GetEventsAsync(organizationId, new EventQuery(), CancellationToken.None);
        Assert.Equal("Europe/Berlin", list.TimeZone);
        Assert.Single(list.Items);
    }

    /// <summary>Ergänzt Mitgliedertermine um Kurstermine bestätigter Buchungen und sortiert sie gemeinsam.</summary>
    [Fact]
    public async Task MemberEventsIncludeSessionsOfConfirmedCourseBookings()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid();
        var waitlistedMemberId = Guid.NewGuid(); var waitlistedAccountId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var location = new Location
        {
            LocationId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Vereinsheim", Address = "Hauptstraße 1"
        };
        var course = new Course
        {
            CourseId = Guid.NewGuid(), OrganizationId = organizationId, Title = "Pilates",
            Description = "Gymnastik mit Musik", Category = "Gesundheit", LocationId = location.LocationId,
            MemberPrice = 30m, ExternalPrice = 80m, Currency = "EUR", MinParticipants = 1, MaxParticipants = 5,
            RegistrationDeadline = now.AddDays(5), CancellationFee = 0m, IsPublished = true,
            CreatedAt = now, UpdatedAt = now
        };
        var sessionStart = new DateTimeOffset(2027, 7, 1, 17, 0, 0, TimeSpan.Zero);
        var session = new CourseSession
        {
            CourseSessionId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
            Title = "Einheit 1", StartsAt = sessionStart, EndsAt = sessionStart.AddHours(1)
        };
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Members.AddRange(
            new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" },
            new Member { MemberId = waitlistedMemberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        db.MemberAccounts.AddRange(
            new MemberAccount { MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
                Email = "m@example.invalid", NormalizedEmail = "M@EXAMPLE.INVALID" },
            new MemberAccount { MemberAccountId = waitlistedAccountId, OrganizationId = organizationId, MemberId = waitlistedMemberId,
                Email = "w@example.invalid", NormalizedEmail = "W@EXAMPLE.INVALID" });
        db.Locations.Add(location);
        db.Courses.Add(course);
        db.CourseSessions.Add(session);
        db.CourseEnrollments.AddRange(
            new CourseEnrollment
            {
                CourseEnrollmentId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
                MemberId = memberId, Status = "Confirmed", PriceAtEnrollment = 30m, CancellationFee = 0m,
                Currency = "EUR", PaymentStatus = "Open", CreatedAt = now
            },
            new CourseEnrollment
            {
                CourseEnrollmentId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
                MemberId = waitlistedMemberId, Status = "Waitlisted", PriceAtEnrollment = 30m, CancellationFee = 0m,
                Currency = "EUR", PaymentStatus = "Open", CreatedAt = now
            });
        await db.SaveChangesAsync();
        var service = new EventService(db);
        var eventStart = sessionStart.AddHours(-2);
        await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Vereinsabend", eventStart, eventStart.AddHours(1)), CancellationToken.None);

        var visible = await service.GetMemberEventsAsync(accountId, CancellationToken.None);
        Assert.Equal(2, visible.Count);
        Assert.Equal("Event", visible[0].Source);
        Assert.Equal("Vereinsabend", visible[0].Title);
        var courseItem = visible[1];
        Assert.Equal("Course", courseItem.Source);
        Assert.Equal(session.CourseSessionId, courseItem.EventId);
        Assert.Equal("Pilates – Einheit 1", courseItem.Title);
        Assert.Equal(sessionStart, courseItem.StartsAt);
        Assert.Equal(sessionStart.AddHours(1), courseItem.EndsAt);
        Assert.Equal("Vereinsheim", courseItem.LocationName);
        Assert.Equal("Hauptstraße 1", courseItem.LocationAddress);
        Assert.Equal("Confirmed", courseItem.MyStatus);
        var waitlistedVisible = await service.GetMemberEventsAsync(waitlistedAccountId, CancellationToken.None);
        Assert.DoesNotContain(waitlistedVisible, item => item.Source == "Course");
    }

    /// <summary>Erzeugt Kalenderdateien nur für sichtbare Termine und bestätigte Kurstermine und liefert sie über den Mitglieder-Endpunkt aus.</summary>
    [Fact]
    public async Task MemberCalendarFileIsScopedToVisibleEventsAndCourseSessions()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid();
        var hiddenGroup = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var location = new Location
        {
            LocationId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Gymnastikhalle", Address = "Turnweg 3"
        };
        var course = new Course
        {
            CourseId = Guid.NewGuid(), OrganizationId = organizationId, Title = "Pilates",
            Description = "Gymnastik mit Musik", Category = "Gesundheit", LocationId = location.LocationId,
            MemberPrice = 30m, ExternalPrice = 80m, Currency = "EUR", MinParticipants = 1, MaxParticipants = 5,
            RegistrationDeadline = now.AddDays(5), CancellationFee = 0m, IsPublished = true,
            CreatedAt = now, UpdatedAt = now
        };
        var sessionStart = new DateTimeOffset(2027, 7, 1, 17, 0, 0, TimeSpan.Zero);
        var session = new CourseSession
        {
            CourseSessionId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
            Title = "Einheit 1", StartsAt = sessionStart, EndsAt = sessionStart.AddHours(1)
        };
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin" });
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "m@example.invalid", NormalizedEmail = "M@EXAMPLE.INVALID"
        });
        db.Groups.Add(new Group { GroupId = hiddenGroup, OrganizationId = organizationId, Name = "Fußball" });
        db.Locations.Add(location);
        db.Courses.Add(course);
        db.CourseSessions.Add(session);
        db.CourseEnrollments.Add(new CourseEnrollment
        {
            CourseEnrollmentId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = course.CourseId,
            MemberId = memberId, Status = "Confirmed", PriceAtEnrollment = 30m, CancellationFee = 0m,
            Currency = "EUR", PaymentStatus = "Open", CreatedAt = now
        });
        await db.SaveChangesAsync();
        var service = new EventService(db);
        var start = new DateTimeOffset(2027, 6, 1, 18, 0, 0, TimeSpan.Zero);
        var visibleEvent = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Jahresempfang, groß", start, start.AddHours(2))
            {
                Description = "Mitglieder; willkommen", LocationName = "Vereinsheim, Saal"
            }, CancellationToken.None);
        var hiddenEvent = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Geheimes Training", start.AddDays(1), start.AddDays(1).AddHours(1))
            {
                Visibility = "Group", TargetGroupIds = [hiddenGroup]
            }, CancellationToken.None);

        var eventCalendar = await service.GetMemberCalendarAsync(accountId, visibleEvent.EventId, CancellationToken.None);
        Assert.NotNull(eventCalendar);
        Assert.Equal("Jahresempfang, groß.ics", eventCalendar!.FileName);
        var eventText = Encoding.UTF8.GetString(eventCalendar.Content);
        Assert.Contains("BEGIN:VCALENDAR\r\n", eventText);
        Assert.Contains("METHOD:PUBLISH\r\n", eventText);
        Assert.Equal(1, eventText.Split("BEGIN:VEVENT").Length - 1);
        Assert.Contains($"UID:{visibleEvent.EventId}@weverein\r\n", eventText);
        Assert.Contains("DTSTART:20270601T180000Z\r\n", eventText);
        Assert.Contains("DTEND:20270601T200000Z\r\n", eventText);
        Assert.Contains("SUMMARY:Jahresempfang\\, groß\r\n", eventText);
        Assert.Contains("DESCRIPTION:Mitglieder\\; willkommen\r\n", eventText);
        Assert.Contains("LOCATION:Vereinsheim\\, Saal\r\n", eventText);
        Assert.DoesNotContain("\n", eventText.Replace("\r\n", string.Empty));

        Assert.Null(await service.GetMemberCalendarAsync(accountId, hiddenEvent.EventId, CancellationToken.None));
        Assert.Null(await service.GetMemberCalendarAsync(accountId, Guid.NewGuid(), CancellationToken.None));

        var courseCalendar = await service.GetMemberCalendarAsync(accountId, session.CourseSessionId, CancellationToken.None);
        Assert.NotNull(courseCalendar);
        Assert.Equal("Pilates – Einheit 1.ics", courseCalendar!.FileName);
        var courseText = Encoding.UTF8.GetString(courseCalendar.Content);
        Assert.Contains($"UID:{session.CourseSessionId}@weverein\r\n", courseText);
        Assert.Contains("SUMMARY:Pilates – Einheit 1\r\n", courseText);
        Assert.Contains("LOCATION:Gymnastikhalle\\, Turnweg 3\r\n", courseText);
        Assert.Contains("METHOD:PUBLISH\r\n", courseText);

        var controller = new MemberAccessController(null!, null!, service, null!, null!, NullLogger<MemberAccessController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = CreateHttpContext(organizationId, accountId) }
        };
        var file = Assert.IsType<FileContentResult>(await controller.EventCalendar(visibleEvent.EventId, CancellationToken.None));
        Assert.Equal("text/calendar; charset=utf-8", file.ContentType);
        Assert.Equal("Jahresempfang, groß.ics", file.FileDownloadName);
        Assert.NotEmpty(file.FileContents);
        Assert.IsType<NotFoundResult>(await controller.EventCalendar(hiddenEvent.EventId, CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.EventCalendar(Guid.NewGuid(), CancellationToken.None));
    }

    /// <summary>Löscht einen Termin erst nach Bestätigung samt abhängiger Daten und sichert verknüpfte Sitzungen ab.</summary>
    [Fact]
    public async Task DeleteEventRequiresConfirmationRemovesRelatedDataAndBlocksMeetings()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();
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
        var service = new EventService(db);
        var start = new DateTimeOffset(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
        var created = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Sommerfest", start, start.AddHours(1)), CancellationToken.None);
        await service.SaveParticipationAsync(organizationId, created.EventId, memberId, "Confirmed", actorId, CancellationToken.None);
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
        var meeting = new Meeting
        {
            MeetingId = Guid.NewGuid(), OrganizationId = organizationId, EventId = created.EventId,
            Agenda = "[]", Status = "Draft"
        };
        db.Meetings.Add(meeting);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.DeleteEventAsync(organizationId, actorId, created.EventId, true, CancellationToken.None));
        Assert.NotNull(await db.Events.FindAsync(created.EventId));
        db.Meetings.Remove(meeting);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DeleteEventAsync(organizationId, actorId, created.EventId, false, CancellationToken.None));
        Assert.False(await service.DeleteEventAsync(Guid.NewGuid(), actorId, created.EventId, true, CancellationToken.None));
        Assert.False(await service.DeleteEventAsync(organizationId, actorId, Guid.NewGuid(), true, CancellationToken.None));
        Assert.True(await service.DeleteEventAsync(organizationId, actorId, created.EventId, true, CancellationToken.None));

        Assert.Null(await db.Events.FindAsync(created.EventId));
        Assert.Empty(await db.EventParticipations.ToListAsync());
        Assert.Empty(await db.EventInvitations.ToListAsync());
        Assert.Empty(await db.EventInvitationRecipients.ToListAsync());
        Assert.Empty(await db.EventNotices.ToListAsync());
        Assert.Empty(await db.PushDeliveries.ToListAsync());
        Assert.Null(await service.GetEventAsync(organizationId, created.EventId, CancellationToken.None));
        var audit = Assert.Single(await db.AuditEntries.Where(item => item.Action == "EventDeleted").ToListAsync());
        Assert.Equal((organizationId, actorId, created.EventId), (audit.OrganizationId, audit.AdministratorId, audit.EntityId));
    }

    /// <summary>Meldet fehlende Bestätigung als ungültige Anfrage und eine Sitzungsbindung als Konflikt.</summary>
    [Fact]
    public async Task DeleteEventControllerMapsMissingConfirmationAndMeetingConflict()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var controller = CreateEventsController(db, organizationId, actorId);
        var start = new DateTimeOffset(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
        var created = await new EventService(db).CreateEventAsync(organizationId, actorId,
            new EventRequest("Sommerfest", start, start.AddHours(1)), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(await controller.DeleteEvent(created.EventId, false, CancellationToken.None));
        db.Meetings.Add(new Meeting
        {
            MeetingId = Guid.NewGuid(), OrganizationId = organizationId, EventId = created.EventId,
            Agenda = "[]", Status = "Draft"
        });
        await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await controller.DeleteEvent(created.EventId, true, CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.DeleteEvent(Guid.NewGuid(), true, CancellationToken.None));
    }

    /// <summary>Verlangt für Orte einen Namen und lehnt fremde Organisationen ab.</summary>
    [Fact]
    public async Task LocationsRequireNameAndRemainOrganizationScoped()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var foreignOrganization = Guid.NewGuid();
        var controller = CreateLocationsController(db, organizationId, Guid.NewGuid());
        var invalid = await controller.Create(new LocationRequest { Name = " " }, CancellationToken.None);
        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value).Errors;
        Assert.Contains(nameof(LocationRequest.Name), errors.Keys);

        var service = new EventService(db);
        var created = await service.CreateLocationAsync(organizationId, Guid.NewGuid(), new LocationRequest { Name = "Saal" }, CancellationToken.None);
        var foreign = await service.UpdateLocationAsync(foreignOrganization, Guid.NewGuid(), created.LocationId,
            new LocationRequest { Name = "Fremd" }, CancellationToken.None);
        Assert.Null(foreign);
        var start = new DateTimeOffset(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateEventAsync(foreignOrganization, Guid.NewGuid(),
            new EventRequest("Fremder Ort", start, start.AddHours(1)) { LocationId = created.LocationId }, CancellationToken.None));
    }

    /// <summary>Berücksichtigt Zeitraumüberschneidungen, Punkttermine, Ortsnamen und Organisationsgrenzen.</summary>
    [Fact]
    public async Task CalendarQueryIncludesOverlapsAndSearchesLocations()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var service = new EventService(db);
        var from = new DateTimeOffset(2027, 5, 1, 0, 0, 0, TimeSpan.Zero);
        var until = from.AddDays(1);
        var location = await service.CreateLocationAsync(organizationId, actorId,
            new LocationRequest { Name = "Vereinsheim" }, CancellationToken.None);
        var spanning = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Begann früher", from.AddHours(-1), from.AddHours(1)) { LocationId = location.LocationId }, CancellationToken.None);
        var point = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Punkttermin", from, from) { LocationName = "Vereinsplatz" }, CancellationToken.None);
        var umlaut = await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Übung", from.AddHours(2), from.AddHours(3)) { LocationName = "Übungsraum" }, CancellationToken.None);
        await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Endet an Grenze", from.AddHours(-2), from), CancellationToken.None);
        await service.CreateEventAsync(organizationId, actorId,
            new EventRequest("Beginnt an Grenze", until, until.AddHours(1)), CancellationToken.None);
        await service.CreateEventAsync(Guid.NewGuid(), actorId,
            new EventRequest("Fremd", from, from.AddHours(1)) { LocationName = "Vereinsplatz" }, CancellationToken.None);
        var result = await service.GetEventsAsync(organizationId, new EventQuery
        {
            OverlapsFrom = from, OverlapsUntil = until, Search = "verein"
        }, CancellationToken.None);
        Assert.Equal(2, result.TotalCount);
        Assert.Contains(result.Items, item => item.EventId == spanning.EventId);
        Assert.Contains(result.Items, item => item.EventId == point.EventId);
        var oldFilter = await service.GetEventsAsync(organizationId, new EventQuery
        {
            StartsAfter = from, StartsBefore = from
        }, CancellationToken.None);
        Assert.Single(oldFilter.Items);
        Assert.Equal(point.EventId, oldFilter.Items[0].EventId);
        var umlautSearch = await service.GetEventsAsync(organizationId, new EventQuery { Search = "übungsraum" }, CancellationToken.None);
        Assert.Single(umlautSearch.Items);
        Assert.Equal(umlaut.EventId, umlautSearch.Items[0].EventId);
    }

    /// <summary>Prüft Unicode-Suche und Zeitraumfilter mit dem SQLite-Datenbanktreiber.</summary>
    [Fact]
    public async Task CalendarSearchHandlesUmlautsInSqlite()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=False");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var start = new DateTimeOffset(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
        db.Events.Add(new Event { EventId = Guid.NewGuid(), OrganizationId = organizationId, Title = "Training", LocationText = "Übungsraum", StartsAt = start, EndsAt = start.AddHours(1) });
        await db.SaveChangesAsync();
        var result = await new EventService(db).GetEventsAsync(organizationId, new EventQuery
        {
            Search = "übungsraum", OverlapsFrom = start.AddMinutes(-1), OverlapsUntil = start.AddHours(2)
        }, CancellationToken.None);
        Assert.Single(result.Items);
        Assert.Equal("Training", result.Items[0].Title);
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static EventsController CreateEventsController(WeVereinDbContext db, Guid organizationId, Guid actorId) =>
        new(new EventService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = CreateHttpContext(organizationId, actorId) }
        };

    private static LocationsController CreateLocationsController(WeVereinDbContext db, Guid organizationId, Guid actorId) =>
        new(new EventService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = CreateHttpContext(organizationId, actorId) }
        };

    private static DefaultHttpContext CreateHttpContext(Guid organizationId, Guid actorId)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim("organization_id", organizationId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, actorId.ToString())
        ], "test");
        return new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
    }
}
