using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Kursprogramm, öffentliche und interne Anmeldung, Warteliste, Nachweise, Kursleitung und Kursläufe.</summary>
public sealed class CourseTests
{
    /// <summary>Prüft Kursanlage, Validierung, Veröffentlichung und den datensatzbezogenen Zugriff der Kursleitung.</summary>
    [Fact]
    public async Task CourseAdministrationValidatesAndRestrictsLeadersToAssignedCourses()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var leaderId = Guid.NewGuid();
        var otherLeaderId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        SeedAdministrator(db, organizationId, leaderId, "Lea", "Leitung", "lea@example.invalid");
        SeedAdministrator(db, organizationId, otherLeaderId, "Otto", "Andere", "otto@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        var sender = new TestSender();
        var service = new CourseService(db, sender);
        var start = DateTimeOffset.UtcNow.AddDays(10);
        var baseRequest = ValidCourseRequest(start, leaderId);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, leaderId, sessions: []), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, leaderId, minParticipants: 5, maxParticipants: 2), CancellationToken.None));
        var foreignLocationId = Guid.NewGuid();
        db.Locations.Add(new Location { LocationId = foreignLocationId, OrganizationId = Guid.NewGuid(), Name = "Fremd" });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, leaderId, locationId: foreignLocationId), CancellationToken.None));

        var course = await service.CreateCourseAsync(organizationId, actorId, baseRequest, CancellationToken.None);
        Assert.False(course.IsPublished);
        Assert.Equal(60m, course.MemberPrice);
        Assert.Equal(80m, course.ExternalPrice);
        Assert.Single(course.Sessions);
        Assert.Contains(leaderId, course.LeaderAdministratorIds);
        Assert.Single(course.FormFields);
        Assert.Equal("T-Shirt", course.FormFields[0].Label);
        var overrideCourse = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start.AddDays(2), null, title: "Kurs Freiluft", locationName: "Sportplatz Nord"),
            CancellationToken.None);
        Assert.Null(overrideCourse.LocationId);
        Assert.Equal("Sportplatz Nord", overrideCourse.LocationName);

        var published = await service.UpdateCourseAsync(organizationId, actorId, course.CourseId,
            new CourseRequest { IsPublished = true }, CancellationToken.None);
        Assert.True(published!.IsPublished);

        var second = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start.AddDays(1), otherLeaderId, title: "Zweiter Kurs"), CancellationToken.None);
        var leaderCourses = await service.ListCoursesAsync(organizationId, leaderId, CancellationToken.None);
        Assert.Equal(course.CourseId, Assert.Single(leaderCourses).CourseId);
        var otherCourses = await service.ListCoursesAsync(organizationId, otherLeaderId, CancellationToken.None);
        Assert.Equal(second.CourseId, Assert.Single(otherCourses).CourseId);
        var actorCourses = await service.ListCoursesAsync(organizationId, actorId, CancellationToken.None);
        Assert.Equal(3, actorCourses.Count);
        Assert.True(await service.HasCourseAccessAsync(organizationId, leaderId, CancellationToken.None));
        Assert.False(await service.HasCourseAccessAsync(organizationId, Guid.NewGuid(), CancellationToken.None));

        Assert.NotNull(await service.ListEnrollmentsAsync(organizationId, leaderId, course.CourseId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ListEnrollmentsAsync(organizationId, leaderId, second.CourseId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ExportEnrollmentsAsync(organizationId, leaderId, second.CourseId, CancellationToken.None));
    }

    /// <summary>Prüft, dass einzelne Kurstermine geändert, gelöscht und ergänzt werden können, aber mindestens einer erhalten bleibt.</summary>
    [Fact]
    public async Task CourseSessionsCanBeChangedIndividuallyAndRequireAtLeastOne()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        var service = new CourseService(db, new TestSender());
        var start = DateTimeOffset.UtcNow.AddDays(10);
        var repeated = Enumerable.Range(0, 4)
            .Select(index => new CourseSessionRequest
            {
                Title = "Einheit", StartsAt = start.AddDays(index * 7), EndsAt = start.AddDays(index * 7).AddHours(1.5)
            })
            .ToArray();

        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, null, title: "Kursreihe", sessions: repeated), CancellationToken.None);
        Assert.Equal(4, course.Sessions.Count);
        Assert.All(course.Sessions, session =>
        {
            Assert.Equal("Einheit", session.Title);
            Assert.Equal(TimeSpan.FromHours(1.5), session.EndsAt - session.StartsAt);
        });

        var firstSession = course.Sessions[0];
        var updated = await service.UpdateCourseAsync(organizationId, actorId, course.CourseId, new CourseRequest
        {
            Sessions =
            [
                new CourseSessionRequest
                {
                    CourseSessionId = firstSession.CourseSessionId, Title = "Einheit geändert",
                    StartsAt = firstSession.StartsAt.AddHours(1), EndsAt = firstSession.EndsAt.AddHours(1)
                },
                new CourseSessionRequest
                {
                    Title = "Manuell ergänzt", StartsAt = start.AddDays(35), EndsAt = start.AddDays(35).AddHours(1)
                }
            ]
        }, CancellationToken.None);
        Assert.Equal(2, updated!.Sessions.Count);
        Assert.Contains(updated.Sessions, session => session.CourseSessionId == firstSession.CourseSessionId &&
            session.Title == "Einheit geändert" && session.EndsAt - session.StartsAt == TimeSpan.FromHours(1.5));
        Assert.Contains(updated.Sessions, session => session.Title == "Manuell ergänzt");

        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateCourseAsync(organizationId, actorId,
            course.CourseId, new CourseRequest { Sessions = [] }, CancellationToken.None));
        var remaining = updated.Sessions[0];
        var single = await service.UpdateCourseAsync(organizationId, actorId, course.CourseId, new CourseRequest
        {
            Sessions = [new CourseSessionRequest
            {
                CourseSessionId = remaining.CourseSessionId, Title = remaining.Title,
                StartsAt = remaining.StartsAt, EndsAt = remaining.EndsAt
            }]
        }, CancellationToken.None);
        Assert.Single(single!.Sessions);
    }

    /// <summary>Prüft, dass Kursleitung als freier Name gespeichert und aus der Datenbank nur mit Kurs-Leserecht angeboten wird.</summary>
    [Fact]
    public async Task AvailableLeadersRequireCourseReadPermissionAndLeaderNameIsStored()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var readerId = Guid.NewGuid();
        var roleReaderId = Guid.NewGuid();
        var writerOnlyId = Guid.NewGuid();
        var inactiveReaderId = Guid.NewGuid();
        var deletedReaderId = Guid.NewGuid();
        var otherOrganizationReaderId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        SeedAdministrator(db, organizationId, readerId, "Lea", "Leserecht", "lea@example.invalid");
        SeedAdministrator(db, organizationId, roleReaderId, "Rita", "Rolle", "rita@example.invalid");
        SeedAdministrator(db, organizationId, writerOnlyId, "Werner", "Schreibrecht", "werner@example.invalid");
        SeedAdministrator(db, organizationId, inactiveReaderId, "Ina", "Inaktiv", "ina@example.invalid", "Inactive");
        SeedAdministrator(db, organizationId, deletedReaderId, "Gelöscht", "Leserecht", "geloescht@example.invalid", "Deleted");
        SeedOrganization(db, Guid.NewGuid(), "Anderer Verein");
        var otherOrganizationId = db.Organizations.Local.Single(item => item.Name == "Anderer Verein").OrganizationId;
        SeedAdministrator(db, otherOrganizationId, otherOrganizationReaderId, "Otto", "Anders", "otto@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        await GrantPermissionsAsync(db, organizationId, readerId, "courses.read");
        await GrantPermissionsAsync(db, organizationId, writerOnlyId, "courses.write");
        await GrantPermissionsAsync(db, organizationId, inactiveReaderId, "courses.read");
        await GrantPermissionsAsync(db, organizationId, deletedReaderId, "courses.read");
        await GrantPermissionsAsync(db, otherOrganizationId, otherOrganizationReaderId, "courses.read");
        var role = new OrganizationRole
        {
            RoleId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Kursleser",
            Permissions = System.Text.Json.JsonSerializer.Serialize(new[] { "courses.read" })
        };
        db.OrganizationRoles.Add(role);
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId, AdministratorId = roleReaderId, RoleId = role.RoleId
        });
        await db.SaveChangesAsync();
        var service = new CourseService(db, new TestSender());
        var start = DateTimeOffset.UtcNow.AddDays(10);

        var available = await service.ListAvailableLeadersAsync(organizationId, CancellationToken.None);
        var availableIds = available.Select(item => item.AdministratorId).ToHashSet();
        Assert.Contains(actorId, availableIds);
        Assert.Contains(readerId, availableIds);
        Assert.Contains(roleReaderId, availableIds);
        Assert.DoesNotContain(writerOnlyId, availableIds);
        Assert.DoesNotContain(inactiveReaderId, availableIds);
        Assert.DoesNotContain(deletedReaderId, availableIds);
        Assert.DoesNotContain(otherOrganizationReaderId, availableIds);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, deletedReaderId), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, readerId, leaderName: new string('x', 201)), CancellationToken.None));
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, readerId, title: "Kurs mit freier Leitung", leaderName: "  Externe Trainerin  "),
            CancellationToken.None);
        Assert.Equal("Externe Trainerin", course.LeaderName);
        Assert.Equal(["Externe Trainerin", "Lea Leserecht"], course.LeaderNames);
        Assert.Equal([readerId], course.LeaderAdministratorIds);

        var cleared = await service.UpdateCourseAsync(organizationId, actorId, course.CourseId,
            new CourseRequest { LeaderName = "   " }, CancellationToken.None);
        Assert.Null(cleared!.LeaderName);
        Assert.Equal(["Lea Leserecht"], cleared.LeaderNames);
    }

    /// <summary>Prüft, dass ein Kurs nur für Mitglieder sichtbar bleibt, externe Buchungen abwehrt und Mitgliedsbuchungen zulässt.</summary>
    [Fact]
    public async Task MembersOnlyCourseIsVisiblePubliclyButRejectsExternalEnrollmentAndAllowsMemberBooking()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        var (_, memberAccountId) = await SeedMemberWithAccountAsync(db, organizationId, "Mia", "mia@example.invalid");
        var sender = new TestSender();
        var service = new CourseService(db, sender, CreateSmtpSettings(db));
        var start = DateTimeOffset.UtcNow.AddDays(10);

        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, null, title: "Nur Mitglieder", isPublished: true, isMembersOnly: true),
            CancellationToken.None);
        Assert.True(course.IsMembersOnly);

        var publicCourse = Assert.Single((await service.GetPublicCatalogAsync(
            organizationId, null, null, CancellationToken.None))!.Courses);
        Assert.True(publicCourse.IsMembersOnly);
        Assert.Equal(course.CourseId, publicCourse.CourseId);

        var rejected = await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitPublicEnrollmentAsync(
            organizationId, ValidPublicRequest(course.CourseId, "extern@example.invalid"),
            "https://verein.example", CancellationToken.None));
        Assert.Contains("nur für Mitglieder", rejected.Message);
        Assert.Empty(await db.CourseEnrollments.AsNoTracking().ToListAsync());

        var memberCourses = await service.GetMemberCoursesAsync(memberAccountId, CancellationToken.None);
        Assert.Contains(memberCourses, item => item.CourseId == course.CourseId);
        var enrollment = await service.EnrollMemberAsync(memberAccountId,
            new MemberCourseEnrollmentRequest { CourseId = course.CourseId }, CancellationToken.None);
        Assert.Equal("Confirmed", enrollment.Status);
        Assert.Equal(60m, enrollment.PriceAtEnrollment);

        var cleared = await service.UpdateCourseAsync(organizationId, actorId, course.CourseId,
            new CourseRequest { IsMembersOnly = false }, CancellationToken.None);
        Assert.False(cleared!.IsMembersOnly);
        var external = await service.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "extern@example.invalid"), "https://verein.example", CancellationToken.None);
        Assert.NotNull(external);
    }

    /// <summary>Prüft Double-Opt-in mit einstündiger Reservierung, Warteliste, Nachrücken mit 24 Stunden und Katalogdaten ohne Namen.</summary>
    [Fact]
    public async Task PublicEnrollmentUsesDoubleOptInWaitlistPromotionAndExpiry()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        var sender = new TestSender();
        var service = new CourseService(db, sender, CreateSmtpSettings(db));
        var start = DateTimeOffset.UtcNow.AddDays(10);
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, null, isPublished: true, maxParticipants: 1, category: "Gesundheit"), CancellationToken.None);

        var catalog = await service.GetPublicCatalogAsync(organizationId, "Gesundheit", null, CancellationToken.None);
        Assert.NotNull(catalog);
        var publicCourse = Assert.Single(catalog!.Courses);
        Assert.Equal(1, publicCourse.AvailableSpots);
        Assert.Equal(60m, publicCourse.MemberPrice);
        Assert.Equal(80m, publicCourse.ExternalPrice);
        Assert.DoesNotContain("eins@example.invalid", System.Text.Json.JsonSerializer.Serialize(catalog));
        Assert.Empty((await service.GetPublicCatalogAsync(organizationId, "Musik", null, CancellationToken.None))!.Courses);
        Assert.Single((await service.GetPublicCatalogAsync(organizationId, null, course.CourseId, CancellationToken.None))!.Courses);

        var request = ValidPublicRequest(course.CourseId, "eins@example.invalid");
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitPublicEnrollmentAsync(organizationId,
            new PublicCourseEnrollmentRequest
            {
                CourseId = course.CourseId, FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.invalid",
                PayerMandateConsent = true
            }, null, CancellationToken.None));
        var first = await service.SubmitPublicEnrollmentAsync(organizationId, request, "https://verein.example",
            CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal("PendingConfirmation", first!.Status);
        Assert.Equal("Sent", first.ConfirmationEmailStatus);
        Assert.NotNull(first.ReservationExpiresAt);
        var expectedExpiry = DateTimeOffset.UtcNow.AddHours(1);
        Assert.InRange(first.ReservationExpiresAt!.Value, expectedExpiry.AddMinutes(-2), expectedExpiry.AddMinutes(2));
        Assert.DoesNotContain((await service.GetPublicCatalogAsync(organizationId, null, null, CancellationToken.None))!.Courses,
            item => item.AvailableSpots > 0);
        Assert.Single(await db.EmailLogs.Where(item => item.OrganizationId == organizationId && item.Module == "courses" &&
            item.RelatedEntityType == "CourseEnrollment").ToListAsync());
        Assert.Contains("kursbestaetigung=", sender.Messages[0].Body);
        Assert.Contains(await db.Participants.Where(item => item.ParticipantId != Guid.Empty).ToListAsync(),
            item => item.Email == "eins@example.invalid" && item.ContactDeletedAt == null);

        var second = await service.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "zwei@example.invalid"), "https://verein.example", CancellationToken.None);
        Assert.Equal("Waitlisted", second!.Status);
        Assert.Null(second.ReservationExpiresAt);
        Assert.Equal(1, await db.CourseWaitlistEntries.CountAsync(item => item.Status == "Waiting"));

        // Während eine unbestätigte Reservierung besteht, landet eine weitere Anmeldung nicht vor dem Nachrücker.
        var promotedAt = DateTimeOffset.UtcNow.AddHours(1).AddMinutes(1);
        await service.ProcessBackgroundAsync(promotedAt, CancellationToken.None);
        var expired = await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == first.CourseEnrollmentId);
        Assert.Equal("Cancelled", expired.Status);
        Assert.Equal("Cancelled", expired.PaymentStatus);
        var offered = await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == second.CourseEnrollmentId);
        Assert.Equal("Offered", offered.Status);
        Assert.NotNull(offered.OfferExpiresAt);
        Assert.InRange(offered.OfferExpiresAt!.Value, promotedAt.AddHours(24).AddMinutes(-1), promotedAt.AddHours(24).AddMinutes(1));
        Assert.Contains(sender.Messages, message => message.Subject.Contains("Nachrücken", StringComparison.Ordinal) &&
            message.Body.Contains("https://kurse.example/?kursbestaetigung=", StringComparison.Ordinal));

        var offerMessage = sender.Messages.Last(message => message.Subject.Contains("Nachrücken", StringComparison.Ordinal));
        var token = ExtractToken(offerMessage.Body);
        var whileOffered = await service.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "drei@example.invalid"), "https://verein.example", CancellationToken.None);
        Assert.Equal("Waitlisted", whileOffered!.Status);

        var confirmed = await service.ConfirmPublicEnrollmentAsync(token, CancellationToken.None);
        Assert.NotNull(confirmed);
        Assert.True(confirmed!.Confirmed);
        Assert.Equal("Confirmed", confirmed.Status);
        var confirmedEnrollment = await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == second.CourseEnrollmentId);
        Assert.Equal("Confirmed", confirmedEnrollment.Status);
        Assert.Equal(80m, confirmedEnrollment.PriceAtEnrollment);
        Assert.Null(confirmedEnrollment.ConfirmationTokenHash);
        Assert.Equal("Promoted", (await db.CourseWaitlistEntries.AsNoTracking().SingleAsync(item =>
            item.CourseEnrollmentId == second.CourseEnrollmentId)).Status);
        Assert.Null(await service.ConfirmPublicEnrollmentAsync("ungueltig", CancellationToken.None));

        // Eine abgelaufene Bestätigung gibt den Platz frei und rückt den nächsten Wartenden nach.
        var promotedThird = await service.CancelEnrollmentAsync(organizationId, actorId, course.CourseId,
            second.CourseEnrollmentId, CancellationToken.None);
        Assert.Equal("Cancelled", promotedThird!.Status);
        var thirdOffered = await db.CourseEnrollments.AsNoTracking().SingleAsync(item =>
            item.CourseEnrollmentId == whileOffered.CourseEnrollmentId);
        Assert.Equal("Offered", thirdOffered.Status);
        var thirdToken = ExtractToken(sender.Messages.Last(message =>
            message.Subject.Contains("Nachrücken", StringComparison.Ordinal)).Body);
        var expiredOffer = await db.CourseEnrollments.SingleAsync(item => item.CourseEnrollmentId == whileOffered.CourseEnrollmentId);
        expiredOffer.ConfirmationTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        var expiredConfirmation = await service.ConfirmPublicEnrollmentAsync(thirdToken, CancellationToken.None);
        Assert.NotNull(expiredConfirmation);
        Assert.False(expiredConfirmation!.Confirmed);
        Assert.Equal("Expired", expiredConfirmation.Status);
        Assert.True(EmailLogModules.TryGetPermission("courses", out var policy));
        Assert.Equal("CoursesRead", policy);
    }

    /// <summary>Verhindert Bestätigungslinks ohne öffentliche Basisadresse.</summary>
    [Fact]
    public async Task PublicConfirmationRequiresPublicBaseUrlWhenNoRequestFallbackExists()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        var sender = new TestSender();
        var service = new CourseService(db, sender);
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "extern@example.invalid"), null, CancellationToken.None));
        Assert.Empty(sender.Messages);
        Assert.Empty(await db.CourseEnrollments.AsNoTracking().ToListAsync());
    }

    /// <summary>Prüft, dass bei einem Datenbankfehler keine Bestätigung einer nicht gespeicherten Anmeldung versendet wird.</summary>
    [Fact]
    public async Task PublicEnrollmentDoesNotSendConfirmationWhenSavingFails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        var sender = new TestSender();
        var service = new CourseService(db, sender);
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true), CancellationToken.None);
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER reject_enrollment BEFORE INSERT ON CourseEnrollments BEGIN SELECT RAISE(ABORT, 'rejected'); END;");

        await Assert.ThrowsAsync<DbUpdateException>(() => service.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "extern@example.invalid"), "https://verein.example", CancellationToken.None));
        Assert.Empty(sender.Messages);
        Assert.Empty(await db.CourseEnrollments.AsNoTracking().ToListAsync());
        Assert.Empty(await db.Participants.AsNoTracking().ToListAsync());
    }

    /// <summary>Prüft Mitgliedspreis, hinterlegtes Mandat, externen Pflicht-SEPA, Kurslauf-Export, Einzug, Rückgabe und Zahlungshistorie.</summary>
    [Fact]
    public async Task MemberAndExternalCourseFeesFlowThroughBundledRunAndMemberPaymentHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein",
            """{"sepaCreditorIdentifier":"DE98ZZZ09999999999","sepaCreditorIban":"DE89370400440532013000","sepaCreditorName":"Testverein","sepaPreNotificationLeadDays":14}""");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write", "finance.read", "finance.write");
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", FirstName = "Mina",
            LastName = "Mitglied", PrimaryEmail = "mina@example.invalid", Status = "Active",
            Address = new MemberAddress { Street = "Vereinsweg 1", PostalCode = "12345", City = "Musterstadt" }
        });
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "mina@example.invalid", NormalizedEmail = "MINA@EXAMPLE.INVALID"
        });
        var account = new MemberBankAccount
        {
            MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId, PayerMemberId = memberId,
            Iban = "DE89370400440532013000", AccountHolder = "Mina Mitglied"
        };
        db.MemberBankAccounts.Add(account);
        db.DirectDebitMandates.Add(new DirectDebitMandate
        {
            DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId, PayerMemberId = memberId,
            MemberBankAccountId = account.MemberBankAccountId, MandateReference = "MANDATE-MINA-1",
            GrantedAt = new DateOnly(2020, 1, 1), ValidFrom = new DateOnly(2020, 1, 1), Status = "Active"
        });
        await db.SaveChangesAsync();
        var sender = new TestSender();
        var courses = new CourseService(db, sender);
        var start = DateTimeOffset.UtcNow.AddDays(5);
        var course = await courses.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(start, null, isPublished: true, maxParticipants: 3), CancellationToken.None);
        var memberEnrollment = await courses.EnrollMemberAsync(accountId, new MemberCourseEnrollmentRequest
        {
            CourseId = course.CourseId, Answers = new Dictionary<string, string?> { ["q1"] = "L" }
        }, CancellationToken.None);
        Assert.Equal("Confirmed", memberEnrollment.Status);
        Assert.Equal(60m, memberEnrollment.PriceAtEnrollment);
        Assert.Equal("Open", memberEnrollment.PaymentStatus);
        Assert.Empty(await db.Participants.ToListAsync());

        var external = await courses.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "extern@example.invalid"), "https://verein.example", CancellationToken.None);
        var token = ExtractToken(sender.Messages.Select(message => message.Body)
            .Last(body => body.Contains("kursbestaetigung=", StringComparison.Ordinal)));
        var confirmed = await courses.ConfirmPublicEnrollmentAsync(token, CancellationToken.None);
        Assert.True(confirmed!.Confirmed);
        var externalEnrollment = await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == external!.CourseEnrollmentId);
        Assert.Equal("Confirmed", externalEnrollment.Status);
        Assert.Equal(80m, externalEnrollment.PriceAtEnrollment);
        Assert.Equal("DE89370400440532013000", externalEnrollment.PayerIban);
        Assert.StartsWith("CRS-", externalEnrollment.PayerMandateReference);

        var runs = new CoursePaymentService(db);
        var planned = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));
        var run = await runs.CreateAsync(organizationId, actorId,
            new CreateCoursePaymentRunRequest { PlannedCollectionDate = planned }, CancellationToken.None);
        Assert.Equal(2, run.Items.Count(item => item.Included));
        Assert.Contains(run.Items, item => item.CourseEnrollmentId == memberEnrollment.CourseEnrollmentId &&
            item.Amount == 60m && item.PayerName == "Mina Mitglied");
        Assert.Contains(run.Items, item => item.CourseEnrollmentId == externalEnrollment.CourseEnrollmentId &&
            item.Amount == 80m && item.MandateReference!.StartsWith("CRS-"));
        var exported = await runs.ExportAsync(organizationId, actorId, run.CoursePaymentRunId,
            new ExportCoursePaymentRunRequest { Confirmed = true }, CancellationToken.None);
        Assert.Equal("Exported", exported!.Status);
        Assert.NotNull(exported.PaymentFile);
        var paymentFile = await db.PaymentFiles.AsNoTracking().SingleAsync(item => item.PaymentFileId == exported.PaymentFile!.PaymentFileId);
        Assert.Equal("CourseDirectDebit", paymentFile.PaymentType);
        Assert.Null(paymentFile.ContributionRunId);
        var xml = System.Text.Encoding.UTF8.GetString(paymentFile.FileData);
        Assert.Contains("urn:iso:std:iso:20022:tech:xsd:pain.008.001.02", xml);
        Assert.Contains("MANDATE-MINA-1", xml);
        Assert.Contains(externalEnrollment.PayerMandateReference!, xml);
        Assert.Contains("60.00", xml);
        Assert.Contains("80.00", xml);
        Assert.Equal("Included", (await db.CourseEnrollments.AsNoTracking().SingleAsync(item =>
            item.CourseEnrollmentId == memberEnrollment.CourseEnrollmentId)).PaymentStatus);

        await Assert.ThrowsAsync<InvalidOperationException>(() => courses.CancelEnrollmentAsync(organizationId, actorId,
            course.CourseId, memberEnrollment.CourseEnrollmentId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => courses.CancelMemberEnrollmentAsync(accountId,
            memberEnrollment.CourseEnrollmentId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => courses.MarkEnrollmentPaidAsync(organizationId, actorId,
            course.CourseId, memberEnrollment.CourseEnrollmentId, CancellationToken.None));
        Assert.Equal("Included", (await db.CourseEnrollments.AsNoTracking().SingleAsync(item =>
            item.CourseEnrollmentId == memberEnrollment.CourseEnrollmentId)).PaymentStatus);

        var collected = await runs.ConfirmCollectionAsync(organizationId, actorId, run.CoursePaymentRunId,
            new ConfirmCoursePaymentCollectionRequest { Confirmed = true }, CancellationToken.None);
        Assert.Equal("Collected", collected!.Status);
        Assert.All(collected.Items, item => Assert.True(item.Included));
        Assert.Equal(2, await db.CoursePaymentEvents.CountAsync(item => item.Kind == "Charge"));
        var history = await new MemberPortalService(db).GetPaymentHistoryAsync(accountId, CancellationToken.None);
        Assert.Empty(history.Claims);
        var courseCharge = Assert.Single(history.Payments);
        Assert.Equal("Charge", courseCharge.Kind);
        Assert.Equal("Kurs", courseCharge.GroupName);
        Assert.Equal("Kurs Programm", courseCharge.ContributionGroupName);
        Assert.Equal("Course", courseCharge.Source);
        Assert.Equal(60m, courseCharge.Amount);

        var cancelledAfterCollection = await courses.CancelMemberEnrollmentAsync(accountId,
            memberEnrollment.CourseEnrollmentId, CancellationToken.None);
        Assert.Equal("Cancelled", cancelledAfterCollection!.Status);
        Assert.Equal("Paid", cancelledAfterCollection.PaymentStatus);
        var runAfterCancellation = await runs.GetAsync(organizationId, run.CoursePaymentRunId, CancellationToken.None);
        Assert.Equal(60m, runAfterCancellation!.Items.Single(item => item.CourseEnrollmentId == memberEnrollment.CourseEnrollmentId).Amount);

        var returned = await runs.ReturnEnrollmentAsync(organizationId, actorId, run.CoursePaymentRunId,
            memberEnrollment.CourseEnrollmentId, new ReturnCoursePaymentRequest { Reason = "Kontowechsel" }, CancellationToken.None);
        Assert.Equal("Failed", returned!.Items.Single(item => item.CourseEnrollmentId == memberEnrollment.CourseEnrollmentId).PaymentStatus);
        var historyAfterReturn = await new MemberPortalService(db).GetPaymentHistoryAsync(accountId, CancellationToken.None);
        Assert.Equal(2, historyAfterReturn.Payments.Count);
        Assert.Contains(historyAfterReturn.Payments, item => item.Kind == "Return" && item.Source == "Course" &&
            item.Reason == "Kontowechsel" && item.Amount == 60m && item.ContributionGroupName == "Kurs Programm");

        var storedMember = await db.Members.AsNoTracking().SingleAsync(item => item.MemberId == memberId);
        Assert.Equal("Mina", storedMember.FirstName);
        var exportedFile = await new ContributionRunService(db, new NoPreNotificationSender())
            .GetPaymentFileAsync(organizationId, exported.PaymentFile!.PaymentFileId, CancellationToken.None);
        Assert.NotNull(exportedFile);
        Assert.Equal(paymentFile.FileName, exportedFile!.FileName);
    }

    /// <summary>Prüft die Sperre exportierter Gebühren bei unterschiedlichen Stornobeträgen und einer Rückgabe.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(15, false)]
    [InlineData(15, true)]
    public async Task ExportedCourseFeeCannotBeChangedBeforeRunIsClosed(int cancellationFee, bool returnBeforeCollection)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein",
            """{"sepaCreditorIdentifier":"DE98ZZZ09999999999","sepaCreditorIban":"DE89370400440532013000","sepaCreditorName":"Testverein"}""");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        var sender = new TestSender();
        var courses = new CourseService(db, sender);
        var course = await courses.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, cancellationFee: cancellationFee),
            CancellationToken.None);
        var enrollment = await courses.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "extern@example.invalid"), "https://verein.example", CancellationToken.None);
        await courses.ConfirmPublicEnrollmentAsync(ExtractToken(sender.Messages[0].Body), CancellationToken.None);
        var runs = new CoursePaymentService(db);
        var run = await runs.CreateAsync(organizationId, actorId,
            new CreateCoursePaymentRunRequest { PlannedCollectionDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) }, CancellationToken.None);
        await using var staleDb = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await staleDb.CourseEnrollments.SingleAsync(item => item.CourseEnrollmentId == enrollment!.CourseEnrollmentId);
        await staleDb.CoursePaymentRuns.SingleAsync(item => item.CoursePaymentRunId == run.CoursePaymentRunId);
        var exported = await runs.ExportAsync(organizationId, actorId, run.CoursePaymentRunId,
            new ExportCoursePaymentRunRequest { Confirmed = true }, CancellationToken.None);
        var file = await db.PaymentFiles.AsNoTracking().SingleAsync(item => item.PaymentFileId == exported!.PaymentFile!.PaymentFileId);
        var originalBytes = file.FileData.ToArray();

        var staleCourses = new CourseService(staleDb, new TestSender());
        var staleRuns = new CoursePaymentService(staleDb);
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleRuns.ExportAsync(organizationId, actorId, run.CoursePaymentRunId,
            new ExportCoursePaymentRunRequest { Confirmed = true }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleRuns.DeleteAsync(organizationId, actorId,
            run.CoursePaymentRunId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleCourses.CancelEnrollmentAsync(organizationId, actorId,
            course.CourseId, enrollment!.CourseEnrollmentId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleCourses.MarkEnrollmentPaidAsync(organizationId, actorId,
            course.CourseId, enrollment!.CourseEnrollmentId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => courses.CancelEnrollmentAsync(organizationId, actorId,
            course.CourseId, enrollment!.CourseEnrollmentId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => courses.MarkEnrollmentPaidAsync(organizationId, actorId,
            course.CourseId, enrollment!.CourseEnrollmentId, CancellationToken.None));
        if (returnBeforeCollection)
        {
            await runs.ReturnEnrollmentAsync(organizationId, actorId, run.CoursePaymentRunId, enrollment!.CourseEnrollmentId,
                new ReturnCoursePaymentRequest { Reason = "Rückgabe" }, CancellationToken.None);
            await Assert.ThrowsAsync<InvalidOperationException>(() => courses.CancelEnrollmentAsync(organizationId, actorId,
                course.CourseId, enrollment.CourseEnrollmentId, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => courses.MarkEnrollmentPaidAsync(organizationId, actorId,
                course.CourseId, enrollment.CourseEnrollmentId, CancellationToken.None));
        }
        await runs.ConfirmCollectionAsync(organizationId, actorId, run.CoursePaymentRunId,
            new ConfirmCoursePaymentCollectionRequest { Confirmed = true }, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleRuns.ConfirmCollectionAsync(organizationId, actorId,
            run.CoursePaymentRunId, new ConfirmCoursePaymentCollectionRequest { Confirmed = true }, CancellationToken.None));
        Assert.Equal(originalBytes, (await db.PaymentFiles.AsNoTracking().SingleAsync(item => item.PaymentFileId == file.PaymentFileId)).FileData);
        var events = await db.CoursePaymentEvents.AsNoTracking().Where(item => item.CourseEnrollmentId == enrollment!.CourseEnrollmentId).ToListAsync();
        Assert.Equal(80m, Assert.Single(events).Amount);
        Assert.Equal(returnBeforeCollection ? "Return" : "Charge", events[0].Kind);
        if (!returnBeforeCollection)
        {
            var cancelled = await courses.CancelEnrollmentAsync(organizationId, actorId, course.CourseId,
                enrollment!.CourseEnrollmentId, CancellationToken.None);
            Assert.Equal("Paid", cancelled!.PaymentStatus);
            Assert.Equal(cancellationFee, cancelled.CancellationFee);
        }
    }

    /// <summary>Prüft, dass ein Mitglied für die Kursgebühr das Mandat und Konto seines zugeordneten Zahlers verwendet.</summary>
    [Fact]
    public async Task MemberCourseFeeUsesAssignedPayersMandateAndAccount()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein",
            """{"sepaCreditorIdentifier":"DE98ZZZ09999999999","sepaCreditorIban":"DE89370400440532013000","sepaCreditorName":"Testverein","sepaPreNotificationLeadDays":14}""");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write", "finance.read", "finance.write");
        var (participantMemberId, participantAccountId) = await SeedMemberWithAccountAsync(db, organizationId, "Amelie", "amelie@example.invalid");
        var (payerMemberId, _) = await SeedMemberWithAccountAsync(db, organizationId, "Julius", "julius@example.invalid");
        db.MemberBankAccounts.Add(new MemberBankAccount
        {
            MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId, PayerMemberId = participantMemberId,
            Iban = "DE89370400440532013000", AccountHolder = "Amelie Mitglied"
        });
        var payerAccount = new MemberBankAccount
        {
            MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId, PayerMemberId = payerMemberId,
            Iban = "DE89370400440532013000", AccountHolder = "Amelie Mitglied"
        };
        db.MemberBankAccounts.Add(payerAccount);
        db.DirectDebitMandates.Add(new DirectDebitMandate
        {
            DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId, PayerMemberId = payerMemberId,
            MemberBankAccountId = payerAccount.MemberBankAccountId, MandateReference = "11964",
            GrantedAt = new DateOnly(2025, 2, 13), ValidFrom = new DateOnly(2026, 1, 1), Status = "Active"
        });
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment
        {
            OrganizationId = organizationId, MemberId = participantMemberId, PayerMemberId = payerMemberId
        });
        await db.SaveChangesAsync();
        var courses = new CourseService(db, new TestSender());
        var course = await courses.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(5), null, isPublished: true), CancellationToken.None);
        var enrollment = await courses.EnrollMemberAsync(participantAccountId,
            new MemberCourseEnrollmentRequest { CourseId = course.CourseId }, CancellationToken.None);
        var stored = await db.CourseEnrollments.AsNoTracking().SingleAsync(item =>
            item.CourseEnrollmentId == enrollment.CourseEnrollmentId);
        Assert.Equal(payerMemberId, stored.PayerMemberId);
        Assert.Equal("Julius Mitglied", stored.PayerName);

        var runs = new CoursePaymentService(db);
        var run = await runs.CreateAsync(organizationId, actorId,
            new CreateCoursePaymentRunRequest { PlannedCollectionDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) },
            CancellationToken.None);
        var item = Assert.Single(run.Items, entry => entry.CourseEnrollmentId == enrollment.CourseEnrollmentId);
        Assert.True(item.Included);
        Assert.Null(item.SkipReason);
        Assert.Equal("Julius Mitglied", item.PayerName);
        Assert.Equal("11964", item.MandateReference);
        var exported = await runs.ExportAsync(organizationId, actorId, run.CoursePaymentRunId,
            new ExportCoursePaymentRunRequest { Confirmed = true }, CancellationToken.None);
        Assert.NotNull(exported!.PaymentFile);
        var paymentFile = await db.PaymentFiles.AsNoTracking().SingleAsync(file =>
            file.PaymentFileId == exported.PaymentFile!.PaymentFileId);
        var xml = System.Text.Encoding.UTF8.GetString(paymentFile.FileData);
        Assert.Contains("11964", xml);
        Assert.Contains("DE89370400440532013000", xml);
        Assert.Contains("Amelie Mitglied", xml);
    }

    /// <summary>Prüft, dass ein zugeordneter externer Zahler für die Kursgebühr seines Mitglieds verwendet wird.</summary>
    [Fact]
    public async Task MemberCourseFeeUsesAssignedExternalPayersMandateAndAccount()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein",
            """{"sepaCreditorIdentifier":"DE98ZZZ09999999999","sepaCreditorIban":"DE89370400440532013000","sepaCreditorName":"Testverein","sepaPreNotificationLeadDays":14}""");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write", "finance.read", "finance.write");
        var (participantMemberId, participantAccountId) = await SeedMemberWithAccountAsync(db, organizationId, "Amelie", "amelie@example.invalid");
        var externalPayerId = Guid.NewGuid();
        db.ExternalPayers.Add(new ExternalPayer
        {
            ExternalPayerId = externalPayerId, OrganizationId = organizationId, Name = "Externer Zahler"
        });
        var payerAccount = new MemberBankAccount
        {
            MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId, ExternalPayerId = externalPayerId,
            Iban = "DE89370400440532013000", AccountHolder = "Externer Zahler"
        };
        db.MemberBankAccounts.Add(payerAccount);
        db.DirectDebitMandates.Add(new DirectDebitMandate
        {
            DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId, ExternalPayerId = externalPayerId,
            MemberBankAccountId = payerAccount.MemberBankAccountId, MandateReference = "EXT-11964",
            GrantedAt = new DateOnly(2025, 2, 13), ValidFrom = new DateOnly(2026, 1, 1), Status = "Active"
        });
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment
        {
            OrganizationId = organizationId, MemberId = participantMemberId, ExternalPayerId = externalPayerId
        });
        await db.SaveChangesAsync();
        var courses = new CourseService(db, new TestSender());
        var course = await courses.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(5), null, isPublished: true), CancellationToken.None);
        var enrollment = await courses.EnrollMemberAsync(participantAccountId,
            new MemberCourseEnrollmentRequest { CourseId = course.CourseId }, CancellationToken.None);
        var stored = await db.CourseEnrollments.AsNoTracking().SingleAsync(item =>
            item.CourseEnrollmentId == enrollment.CourseEnrollmentId);
        Assert.Null(stored.PayerMemberId);
        Assert.Equal("Externer Zahler", stored.PayerName);

        var runs = new CoursePaymentService(db);
        var run = await runs.CreateAsync(organizationId, actorId,
            new CreateCoursePaymentRunRequest { PlannedCollectionDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) },
            CancellationToken.None);
        var item = Assert.Single(run.Items, entry => entry.CourseEnrollmentId == enrollment.CourseEnrollmentId);
        Assert.True(item.Included);
        Assert.Equal("Externer Zahler", item.PayerName);
        Assert.Equal("EXT-11964", item.MandateReference);
    }

    /// <summary>Prüft Nachrücken aus der Warteliste für Mitglieder, 24-Stunden-Bestätigung und Stornobetrag.</summary>
    [Fact]
    public async Task MemberWaitlistOfferMustBeConfirmedWithin24HoursAndCancellationUsesUniformFee()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        var memberOne = await SeedMemberWithAccountAsync(db, organizationId, "Eins", "eins@example.invalid");
        var memberTwo = await SeedMemberWithAccountAsync(db, organizationId, "Zwei", "zwei@example.invalid");
        var sender = new TestSender();
        var service = new CourseService(db, sender, CreateSmtpSettings(db));
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, maxParticipants: 1,
                cancellationFee: 15m), CancellationToken.None);
        var first = await service.EnrollMemberAsync(memberOne.AccountId,
            new MemberCourseEnrollmentRequest { CourseId = course.CourseId }, CancellationToken.None);
        var second = await service.EnrollMemberAsync(memberTwo.AccountId,
            new MemberCourseEnrollmentRequest { CourseId = course.CourseId }, CancellationToken.None);
        Assert.Equal("Confirmed", first.Status);
        Assert.Equal("Waitlisted", second.Status);
        var cancelled = await service.CancelMemberEnrollmentAsync(memberOne.AccountId, first.CourseEnrollmentId, CancellationToken.None);
        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.Equal(15m, cancelled.CancellationFee);
        Assert.Equal(15m, cancelled.AmountDue);
        Assert.Equal("Open", cancelled.PaymentStatus);
        var promoted = await service.GetMemberEnrollmentsAsync(memberTwo.AccountId, CancellationToken.None);
        var offered = Assert.Single(promoted);
        Assert.Equal("Offered", offered.Status);
        Assert.NotNull(offered.OfferExpiresAt);
        var confirmed = await service.ConfirmMemberOfferedPlaceAsync(memberTwo.AccountId, second.CourseEnrollmentId, CancellationToken.None);
        Assert.Equal("Confirmed", confirmed!.Status);
        Assert.Equal(60m, confirmed.PriceAtEnrollment);

        var thirdCourse = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(11), null, isPublished: true, maxParticipants: 1,
                cancellationFee: 0m, title: "Dritter"), CancellationToken.None);
        var offer = await service.EnrollMemberAsync(memberOne.AccountId,
            new MemberCourseEnrollmentRequest { CourseId = thirdCourse.CourseId }, CancellationToken.None);
        var waiting = await service.EnrollMemberAsync(memberTwo.AccountId,
            new MemberCourseEnrollmentRequest { CourseId = thirdCourse.CourseId }, CancellationToken.None);
        await service.CancelMemberEnrollmentAsync(memberOne.AccountId, offer.CourseEnrollmentId, CancellationToken.None);
        var promotedWaiting = (await service.GetMemberEnrollmentsAsync(memberTwo.AccountId, CancellationToken.None))
            .Single(item => item.CourseId == thirdCourse.CourseId);
        Assert.Equal("Offered", promotedWaiting.Status);
        await service.ProcessBackgroundAsync(DateTimeOffset.UtcNow.AddHours(25), CancellationToken.None);
        var afterExpiry = (await service.GetMemberEnrollmentsAsync(memberTwo.AccountId, CancellationToken.None))
            .Single(item => item.CourseEnrollmentId == waiting.CourseEnrollmentId);
        Assert.Equal("Cancelled", afterExpiry.Status);
    }

    /// <summary>Prüft die Kontaktlöschung nach Kursende, die Namensaufbewahrung bei Nachweispflicht und den Schutz laufender Kurse.</summary>
    [Fact]
    public async Task BackgroundServiceDeletesParticipantContactsAfterEndAndKeepsProofName()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        var service = new CourseService(db, new TestSender());
        var now = DateTimeOffset.UtcNow;
        var proofCourse = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(now.AddDays(-3), null, isPublished: true, title: "Nachweiskurs"), CancellationToken.None);
        await service.UpdateCourseAsync(organizationId, actorId, proofCourse.CourseId, new CourseRequest
        {
            Sessions = [new CourseSessionRequest { StartsAt = now.AddDays(-3), EndsAt = now.AddDays(-2) }]
        }, CancellationToken.None);
        var noProofCourse = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(now.AddDays(-3), null, isPublished: true, title: "Ohne Nachweis",
                requiresProof: false), CancellationToken.None);
        await service.UpdateCourseAsync(organizationId, actorId, noProofCourse.CourseId, new CourseRequest
        {
            Sessions = [new CourseSessionRequest { StartsAt = now.AddDays(-3), EndsAt = now.AddDays(-2) }]
        }, CancellationToken.None);
        var futureCourse = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(now.AddDays(10), null, isPublished: true, title: "Zukunft"), CancellationToken.None);
        var proofParticipant = new Participant
        {
            ParticipantId = Guid.NewGuid(), OrganizationId = organizationId, FirstName = "Paula", LastName = "Nachweis",
            Email = "paula@example.invalid", Phone = "+49 1", AddressStreet = "Weg 1", AddressPostalCode = "1", AddressCity = "Ort",
            CreatedAt = now.AddDays(-10)
        };
        var noProofParticipant = new Participant
        {
            ParticipantId = Guid.NewGuid(), OrganizationId = organizationId, FirstName = "Nora", LastName = "Ohne",
            Email = "nora@example.invalid", CreatedAt = now.AddDays(-10)
        };
        var futureParticipant = new Participant
        {
            ParticipantId = Guid.NewGuid(), OrganizationId = organizationId, FirstName = "Fritz", LastName = "Futur",
            Email = "fritz@example.invalid", CreatedAt = now.AddDays(-1)
        };
        db.Participants.AddRange(proofParticipant, noProofParticipant, futureParticipant);
        db.CourseEnrollments.AddRange(
            Enrollment(organizationId, proofCourse.CourseId, proofParticipant.ParticipantId, "Confirmed"),
            Enrollment(organizationId, noProofCourse.CourseId, noProofParticipant.ParticipantId, "Confirmed"),
            Enrollment(organizationId, futureCourse.CourseId, futureParticipant.ParticipantId, "Confirmed"));
        await db.SaveChangesAsync();

        var changes = await service.ProcessBackgroundAsync(now, CancellationToken.None);
        Assert.True(changes >= 2);
        var proofStored = await db.Participants.AsNoTracking().SingleAsync(item => item.ParticipantId == proofParticipant.ParticipantId);
        Assert.NotNull(proofStored.ContactDeletedAt);
        Assert.Null(proofStored.Email);
        Assert.Null(proofStored.Phone);
        Assert.Null(proofStored.AddressStreet);
        Assert.Equal("Paula", proofStored.FirstName);
        Assert.Equal("Nachweis", proofStored.LastName);
        var noProofStored = await db.Participants.AsNoTracking().SingleAsync(item => item.ParticipantId == noProofParticipant.ParticipantId);
        Assert.NotNull(noProofStored.ContactDeletedAt);
        Assert.Null(noProofStored.Email);
        Assert.Null(noProofStored.FirstName);
        var futureStored = await db.Participants.AsNoTracking().SingleAsync(item => item.ParticipantId == futureParticipant.ParticipantId);
        Assert.Null(futureStored.ContactDeletedAt);
        Assert.Equal("fritz@example.invalid", futureStored.Email);

        var participants = await service.ListParticipantsAsync(organizationId, "Paula", CancellationToken.None);
        var participant = Assert.Single(participants);
        Assert.Contains(participant.Bookings, booking => booking.CourseTitle == "Nachweiskurs" && booking.Status == "Confirmed");
        var export = await service.ExportEnrollmentsAsync(organizationId, actorId, proofCourse.CourseId, CancellationToken.None);
        Assert.NotNull(export);
        Assert.Contains("Paula Nachweis", System.Text.Encoding.UTF8.GetString(export!.Data));
    }

    /// <summary>Prüft die Kontaktlöschung einer tatsächlichen Selbstzahlerbuchung in Datenbank, Teilnehmerliste und CSV.</summary>
    [Fact]
    public async Task FinishedSelfPayerCourseHidesContactCopiesButKeepsBillingData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        var sender = new TestSender();
        var service = new CourseService(db, sender);
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, requiresProof: false), CancellationToken.None);
        var booking = await service.SubmitPublicEnrollmentAsync(organizationId,
            ValidPublicRequest(course.CourseId, "eva@example.invalid"), "https://verein.example", CancellationToken.None);
        await service.ConfirmPublicEnrollmentAsync(ExtractToken(sender.Messages[0].Body), CancellationToken.None);
        await service.ProcessBackgroundAsync(DateTimeOffset.UtcNow.AddDays(11), CancellationToken.None);
        var stored = await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == booking!.CourseEnrollmentId);
        var participant = await db.Participants.AsNoTracking().SingleAsync(item => item.ParticipantId == stored.ParticipantId);
        Assert.Null(participant.FirstName);
        Assert.Null(participant.LastName);
        Assert.Null(participant.Email);
        Assert.Null(stored.PayerEmail);
        Assert.Equal("Eva Extern", stored.PayerName);
        Assert.Equal("DE89370400440532013000", stored.PayerIban);
        var response = Assert.Single((await service.ListEnrollmentsAsync(organizationId, actorId, course.CourseId, CancellationToken.None))!);
        Assert.Null(response.PayerName);
        Assert.Null(response.PayerEmail);
        Assert.Null(response.PayerInvoiceAddress);
        var csv = System.Text.Encoding.UTF8.GetString((await service.ExportEnrollmentsAsync(organizationId, actorId, course.CourseId, CancellationToken.None))!.Data);
        Assert.DoesNotContain("Eva Extern", csv);
        Assert.DoesNotContain("eva@example.invalid", csv);
        Assert.DoesNotContain("Straße 1", csv);
    }

    /// <summary>Prüft parallele öffentliche Buchungen und Mitgliedsdubletten mit unabhängigen SQLite-Verbindungen.</summary>
    [Fact]
    public async Task ConcurrentBookingsRespectCapacityAndMemberUniqueness()
    {
        var path = Path.Combine(Path.GetTempPath(), $"weverein-course-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False;Default Timeout=30").Options;
        try
        {
            await using var db = new WeVereinDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var organizationId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            SeedOrganization(db, organizationId, "Testverein");
            SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
            var member = await SeedMemberWithAccountAsync(db, organizationId, "Mia", "mia@example.invalid");
            var service = new CourseService(db, new TestSender());
            var course = await service.CreateCourseAsync(organizationId, actorId,
                ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, maxParticipants: 1), CancellationToken.None);
            var memberCourse = await service.CreateCourseAsync(organizationId, actorId,
                ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, maxParticipants: 5), CancellationToken.None);

            var bookings = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => Task.Run(async () =>
            {
                await using var context = new WeVereinDbContext(options);
                return await new CourseService(context, new TestSender()).SubmitPublicEnrollmentAsync(organizationId,
                    ValidPublicRequest(course.CourseId, $"person{index}@example.invalid"), "https://verein.example", CancellationToken.None);
            })));
            Assert.Single(bookings, item => item!.Status == "PendingConfirmation");
            Assert.Equal(3, bookings.Count(item => item!.Status == "Waitlisted"));
            var firstId = bookings.Single(booking => booking!.Status == "PendingConfirmation")!.CourseEnrollmentId;
            var first = await db.CourseEnrollments.SingleAsync(item => item.CourseEnrollmentId == firstId);
            first.Status = "Cancelled";
            await db.SaveChangesAsync();
            await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
            {
                await using var context = new WeVereinDbContext(options);
                await new CourseService(context, new TestSender(), CreateSmtpSettings(context))
                    .ProcessBackgroundAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            })));
            var states = await db.CourseEnrollments.AsNoTracking().Where(item => item.CourseId == course.CourseId).ToListAsync();
            Assert.Single(states, item => item.Status == "Offered");
            Assert.Equal(2, states.Count(item => item.Status == "Waitlisted"));

            var memberResults = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
            {
                await using var context = new WeVereinDbContext(options);
                try
                {
                    await new CourseService(context, new TestSender()).EnrollMemberAsync(member.AccountId,
                        new MemberCourseEnrollmentRequest { CourseId = memberCourse.CourseId }, CancellationToken.None);
                    return true;
                }
                catch (ArgumentException) { return false; }
            })));
            Assert.Single(memberResults, result => result);
            Assert.Single(await db.CourseEnrollments.AsNoTracking().Where(item => item.CourseId == memberCourse.CourseId &&
                item.MemberId == member.MemberId).ToListAsync());
            var secondMember = await SeedMemberWithAccountAsync(db, organizationId, "Max", "max@example.invalid");
            await service.EnrollMemberAsync(secondMember.AccountId, new MemberCourseEnrollmentRequest
            {
                CourseId = memberCourse.CourseId
            }, CancellationToken.None);
            await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateCourseAsync(organizationId, actorId,
                memberCourse.CourseId, new CourseRequest { MaxParticipants = 1 }, CancellationToken.None));
            Assert.Equal(5, await db.Courses.AsNoTracking().Where(item => item.CourseId == memberCourse.CourseId)
                .Select(item => item.MaxParticipants).SingleAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Prüft die Wiederaufnahme einer Warteliste und ihren Vorrang vor neuen Buchungen.</summary>
    [Fact]
    public async Task BackgroundPromotesWaitingPeopleAfterInterruptedRelease()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        var sender = new TestSender();
        var service = new CourseService(db, sender, CreateSmtpSettings(db));
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, maxParticipants: 1), CancellationToken.None);
        var first = await service.SubmitPublicEnrollmentAsync(organizationId, ValidPublicRequest(course.CourseId, "eins@example.invalid"),
            "https://verein.example", CancellationToken.None);
        var second = await service.SubmitPublicEnrollmentAsync(organizationId, ValidPublicRequest(course.CourseId, "zwei@example.invalid"),
            "https://verein.example", CancellationToken.None);
        var original = await db.CourseEnrollments.SingleAsync(item => item.CourseEnrollmentId == first!.CourseEnrollmentId);
        original.Status = "Cancelled";
        await db.SaveChangesAsync();
        var third = await service.SubmitPublicEnrollmentAsync(organizationId, ValidPublicRequest(course.CourseId, "drei@example.invalid"),
            "https://verein.example", CancellationToken.None);
        Assert.Equal("Waitlisted", third!.Status);
        await service.ProcessBackgroundAsync(DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Equal("Offered", (await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == second!.CourseEnrollmentId)).Status);
        Assert.Equal("Waitlisted", (await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == third.CourseEnrollmentId)).Status);
    }

    /// <summary>Prüft, dass Stornierungen nach Kursende kein neues Wartelistenangebot auslösen.</summary>
    [Fact]
    public async Task CancellationAfterCourseEndDoesNotPromoteWaitlist()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        var service = new CourseService(db, new TestSender(), CreateSmtpSettings(db));
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, maxParticipants: 1), CancellationToken.None);
        var first = await service.SubmitPublicEnrollmentAsync(organizationId, ValidPublicRequest(course.CourseId, "eins@example.invalid"),
            "https://verein.example", CancellationToken.None);
        var second = await service.SubmitPublicEnrollmentAsync(organizationId, ValidPublicRequest(course.CourseId, "zwei@example.invalid"),
            "https://verein.example", CancellationToken.None);
        var session = await db.CourseSessions.SingleAsync(item => item.CourseId == course.CourseId);
        session.StartsAt = DateTimeOffset.UtcNow.AddDays(-2);
        session.EndsAt = DateTimeOffset.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();
        await service.CancelEnrollmentAsync(organizationId, actorId, course.CourseId, first!.CourseEnrollmentId, CancellationToken.None);
        await service.ProcessBackgroundAsync(DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Equal("Waitlisted", (await db.CourseEnrollments.AsNoTracking().SingleAsync(item => item.CourseEnrollmentId == second!.CourseEnrollmentId)).Status);
    }

    /// <summary>Prüft, dass ein Mitglied Kurse für Personen seiner Zahlergemeinschaft mitbuchen kann und fremde Ziele abgelehnt werden.</summary>
    [Fact]
    public async Task MemberCanBookCourseForPayerGroupMembersAndForeignMembersAreRejected()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "courses.read", "courses.write");
        var (payerMemberId, payerAccountId) = await SeedMemberWithAccountAsync(db, organizationId, "Paula", "paula@example.invalid");
        var (childMemberId, childAccountId) = await SeedMemberWithAccountAsync(db, organizationId, "Kalle", "kalle@example.invalid");
        var (partnerMemberId, _) = await SeedMemberWithAccountAsync(db, organizationId, "Petra", "petra@example.invalid");
        var (foreignMemberId, _) = await SeedMemberWithAccountAsync(db, organizationId, "Fremd", "fremd@example.invalid");
        db.ContributionPayerAssignments.AddRange(
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = childMemberId, PayerMemberId = payerMemberId },
            new ContributionPayerAssignment { OrganizationId = organizationId, MemberId = partnerMemberId, PayerMemberId = payerMemberId });
        await db.SaveChangesAsync();
        var service = new CourseService(db, new TestSender(), CreateSmtpSettings(db));
        var course = await service.CreateCourseAsync(organizationId, actorId,
            ValidCourseRequest(DateTimeOffset.UtcNow.AddDays(10), null, isPublished: true, maxParticipants: 5),
            CancellationToken.None);

        var group = await service.GetMemberPayerGroupAsync(payerAccountId, CancellationToken.None);
        Assert.Contains(group, item => item.MemberId == payerMemberId);
        Assert.Contains(group, item => item.MemberId == childMemberId);
        Assert.Contains(group, item => item.MemberId == partnerMemberId);
        Assert.DoesNotContain(group, item => item.MemberId == foreignMemberId);

        var childBooking = await service.EnrollMemberAsync(payerAccountId, new MemberCourseEnrollmentRequest
        {
            CourseId = course.CourseId, TargetMemberId = childMemberId
        }, CancellationToken.None);
        Assert.Equal(childMemberId, childBooking.TargetMemberId);
        Assert.True(childBooking.IsPayerGroupMember);
        Assert.Equal(60m, childBooking.PriceAtEnrollment);
        var stored = await db.CourseEnrollments.AsNoTracking().SingleAsync(item =>
            item.CourseEnrollmentId == childBooking.CourseEnrollmentId);
        Assert.Equal(childMemberId, stored.MemberId);
        Assert.Null(stored.ParticipantId);
        Assert.Equal(payerMemberId, stored.PayerMemberId);
        Assert.Equal("Paula Mitglied", stored.PayerName);

        await Assert.ThrowsAsync<ArgumentException>(() => service.EnrollMemberAsync(payerAccountId,
            new MemberCourseEnrollmentRequest { CourseId = course.CourseId, TargetMemberId = foreignMemberId },
            CancellationToken.None));

        var ownBooking = await service.EnrollMemberAsync(payerAccountId,
            new MemberCourseEnrollmentRequest { CourseId = course.CourseId }, CancellationToken.None);
        Assert.False(ownBooking.IsPayerGroupMember);
        var childBookings = await service.GetMemberEnrollmentsAsync(childAccountId, CancellationToken.None);
        Assert.Single(childBookings, item => item.CourseEnrollmentId == childBooking.CourseEnrollmentId);

        var ownVisible = await service.GetMemberEnrollmentsAsync(payerAccountId, CancellationToken.None);
        Assert.Contains(ownVisible, item => item.CourseEnrollmentId == childBooking.CourseEnrollmentId &&
            item.ParticipantName == "Kalle Mitglied" && item.IsPayerGroupMember);
        var cancelled = await service.CancelMemberEnrollmentAsync(payerAccountId, childBooking.CourseEnrollmentId,
            CancellationToken.None);
        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.Equal("Kalle Mitglied", cancelled.ParticipantName);
    }

    /// <summary>Prüft, dass ein Rollenverwalter die neuen Kursrechte zur Einführung selbst über Rollen vergeben und sich zuweisen kann.</summary>
    [Fact]
    public async Task RoleManagerCanAssignCoursePermissionsToRoleAndSelf()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId, "Ada", "Admin", "admin@example.invalid");
        await GrantPermissionsAsync(db, organizationId, actorId, "administration.read", "administration.write", "roles.manage");
        var service = AdministrationTests.CreateAdministrationService(db);
        var role = await service.CreateRoleAsync(organizationId, actorId,
            new RoleRequest("Kursverwaltung", ["courses.read", "courses.write"]), CancellationToken.None);
        Assert.Equal(["courses.read", "courses.write"], role.Permissions.Order());
        var updated = await service.UpdateAdministratorAsync(organizationId, actorId, actorId,
            new AdministratorUpdateRequest { RoleIds = [role.RoleId] }, CancellationToken.None);
        Assert.NotNull(updated);
        var effective = await EffectivePermissions.GetAsync(db, organizationId, actorId, CancellationToken.None);
        Assert.Contains("courses.read", effective);
        Assert.Contains("courses.write", effective);
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank für die Kurstests.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    /// <summary>Erstellt SMTP-Einstellungen ausschließlich aus der Anwendungskonfiguration.</summary>
    private static ISmtpSettingsService CreateSmtpSettings(WeVereinDbContext db) =>
        new SmtpSettingsService(db, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Smtp:PublicBaseUrl"] = "https://kurse.example"
        }).Build(), new TestSmtpProtector());

    /// <summary>Ersetzt den SMTP-Passwortschutz in Tests ohne gespeichertes Passwort.</summary>
    private sealed class TestSmtpProtector : ISmtpSettingsProtector
    {
        /// <summary>Gibt den Testwert unverändert zurück.</summary>
        public string Protect(string password) => password;
        /// <summary>Gibt den Testwert unverändert zurück.</summary>
        public string Unprotect(string encryptedPassword) => encryptedPassword;
    }

    /// <summary>Legt eine Organisation mit optionalen Einstellungen an.</summary>
    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId, string name, string settings = "{}")
    {
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId, Name = name, Settings = settings, CreatedAt = DateTimeOffset.UtcNow
        });
        db.SaveChanges();
    }

    /// <summary>Legt ein Administrationskonto an.</summary>
    private static void SeedAdministrator(
        WeVereinDbContext db, Guid organizationId, Guid administratorId, string firstName, string lastName, string email,
        string status = "Active")
    {
        db.Users.Add(new Administrator
        {
            Id = administratorId, OrganizationId = organizationId, UserName = email, Email = email,
            NormalizedEmail = email.ToUpperInvariant(), NormalizedUserName = email.ToUpperInvariant(),
            FirstName = firstName, LastName = lastName, Status = status
        });
        db.SaveChanges();
    }

    /// <summary>Vergibt direkte Berechtigungen an ein Administrationskonto.</summary>
    private static async Task GrantPermissionsAsync(
        WeVereinDbContext db, Guid organizationId, Guid administratorId, params string[] permissions)
    {
        foreach (var permission in permissions)
            db.UserClaims.Add(new IdentityUserClaim<Guid>
            {
                UserId = administratorId, ClaimType = "permission", ClaimValue = permission
            });
        await db.SaveChangesAsync();
    }

    /// <summary>Legt ein Mitglied mit Mitgliederzugang an.</summary>
    private static async Task<(Guid MemberId, Guid AccountId)> SeedMemberWithAccountAsync(
        WeVereinDbContext db, Guid organizationId, string name, string email)
    {
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", FirstName = name,
            LastName = "Mitglied", PrimaryEmail = email, Status = "Active"
        });
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = email, NormalizedEmail = email.ToUpperInvariant()
        });
        await db.SaveChangesAsync();
        return (memberId, accountId);
    }

    /// <summary>Erstellt eine gültige Kursanfrage.</summary>
    private static CourseRequest ValidCourseRequest(
        DateTimeOffset start, Guid? leaderId, string title = "Kurs Programm", bool isPublished = false,
        int minParticipants = 1, int maxParticipants = 5, decimal cancellationFee = 10m, string? category = null,
        IReadOnlyList<CourseSessionRequest>? sessions = null, Guid? locationId = null, bool requiresProof = true,
        string? locationName = null, string? leaderName = null, bool isMembersOnly = false) =>
        new()
        {
            Title = title,
            Description = "Beschreibung",
            Category = category ?? "Allgemein",
            LocationId = locationId,
            LocationName = locationName,
            LeaderName = leaderName,
            MemberPrice = 60m,
            ExternalPrice = 80m,
            Currency = "EUR",
            MinParticipants = minParticipants,
            MaxParticipants = maxParticipants,
            RegistrationDeadline = start.AddDays(-1),
            CancellationFee = cancellationFee,
            RequiresParticipationProof = requiresProof,
            IsPublished = isPublished,
            IsMembersOnly = isMembersOnly,
            Sessions = sessions ?? [new CourseSessionRequest { Title = "Tag 1", StartsAt = start, EndsAt = start.AddHours(2) }],
            LeaderAdministratorIds = leaderId is null ? [] : [leaderId.Value],
            FormFields = [new CourseFormFieldRequest { Key = "q1", Label = "T-Shirt", Type = "Text", Required = false }]
        };

    /// <summary>Erstellt eine vollständige externe Anmeldung mit Pflicht-SEPA-Verbindung.</summary>
    private static PublicCourseEnrollmentRequest ValidPublicRequest(Guid courseId, string email) =>
        new()
        {
            CourseId = courseId, FirstName = "Eva", LastName = "Extern", Email = email,
            Phone = "+49 123", Street = "Straße 1", PostalCode = "12345", City = "Ort",
            PayerIsParticipant = true, PayerIban = "DE89370400440532013000",
            PayerAccountHolder = "Eva Extern", PayerMandateConsent = true,
            Answers = new Dictionary<string, string?> { ["q1"] = "M" }
        };

    /// <summary>Erstellt eine Kursanmeldung für Datenbanktests.</summary>
    private static CourseEnrollment Enrollment(Guid organizationId, Guid courseId, Guid participantId, string status) =>
        new()
        {
            CourseEnrollmentId = Guid.NewGuid(), OrganizationId = organizationId, CourseId = courseId,
            ParticipantId = participantId, Status = status, PriceAtEnrollment = 80m, Currency = "EUR",
            PaymentStatus = "Open", CreatedAt = DateTimeOffset.UtcNow.AddDays(-3)
        };

    /// <summary>Liest das Bestätigungstoken aus einem E-Mail-Text.</summary>
    private static string ExtractToken(string body)
    {
        var match = Regex.Match(body, @"kursbestaetigung=([A-Za-z0-9_\-]+)");
        Assert.True(match.Success, "Bestätigungslink fehlt in der E-Mail.");
        return Uri.UnescapeDataString(match.Groups[1].Value);
    }

    /// <summary>Erfasst ausgehende Nachrichten im Arbeitsspeicher.</summary>
    private sealed class TestSender : IEmailSender
    {
        /// <summary>Liste der erfassten Nachrichten.</summary>
        public List<(string Recipient, string Subject, string Body)> Messages { get; } = [];

        /// <summary>Speichert Empfänger, Betreff und Text.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken)
        {
            Messages.Add((recipientEmail, subject, body));
            return Task.CompletedTask;
        }
    }

    /// <summary>Simuliert einen nicht benötigten Vorabinformationsversand.</summary>
    private sealed class NoPreNotificationSender : IContributionPreNotificationSender
    {
        /// <summary>Wirft einen Fehler, da Kurstests diesen Versand nicht verwenden.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
