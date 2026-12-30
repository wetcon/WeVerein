using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Datenschutz, Widerruf und den Inhalt der lesbaren Kalenderabos.</summary>
public sealed class CalendarSubscriptionTests
{
    /// <summary>Faltet lange UTF-8-Werte normgerecht und erhält den ursprünglichen Termintext.</summary>
    [Fact]
    public void FeedFoldsUtf8LinesWithoutLosingText()
    {
        var title = string.Concat(Enumerable.Repeat("Äpfel, ", 30));
        var now = DateTimeOffset.UtcNow;
        var text = Encoding.UTF8.GetString(CalendarFile.BuildFeed([new CalendarFeedEntry(Guid.NewGuid(), title, null, now, now.AddHours(1), null)]));
        Assert.All(text.Split("\r\n"), line => Assert.True(Encoding.UTF8.GetByteCount(line) <= 75));
        Assert.Contains("SUMMARY:" + CalendarFile.EscapeText(title), text.Replace("\r\n ", ""));
    }

    /// <summary>Filtert öffentliche und persönliche Feeds bei jedem Abruf nach dem aktuellen Zustand.</summary>
    [Fact]
    public async Task FeedsRespectVisibilityAndRevocation()
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new WeVereinDbContext(options);
        var org = Guid.NewGuid(); var otherOrg = Guid.NewGuid(); var member = Guid.NewGuid(); var accountId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.Organizations.Add(new Organization { OrganizationId = org, Name = "Verein" });
        db.Members.Add(new Member { MemberId = member, OrganizationId = org, MemberType = "Person", Status = "Active" });
        var account = new MemberAccount { MemberAccountId = accountId, OrganizationId = org, MemberId = member, Email = "m@example.invalid", NormalizedEmail = "M@EXAMPLE.INVALID", VerifiedAt = now };
        db.MemberAccounts.Add(account);
        var publicEvent = new Event { EventId = Guid.NewGuid(), OrganizationId = org, Title = "Öffentlich", Visibility = "Public", StartsAt = now, EndsAt = now.AddHours(1) };
        var internalEvent = new Event { EventId = Guid.NewGuid(), OrganizationId = org, Title = "Intern", Visibility = "Internal", StartsAt = now, EndsAt = now.AddHours(1) };
        var courseId = Guid.NewGuid();
        db.Courses.Add(new Course { CourseId = courseId, OrganizationId = org, Title = "Tanzkurs", Category = "Sport", Currency = "EUR", CreatedAt = now, UpdatedAt = now });
        db.CourseSessions.Add(new CourseSession { CourseSessionId = Guid.NewGuid(), OrganizationId = org, CourseId = courseId, StartsAt = now, EndsAt = now.AddHours(1) });
        var enrollment = new CourseEnrollment { CourseEnrollmentId = Guid.NewGuid(), OrganizationId = org, CourseId = courseId, MemberId = member, Status = "Confirmed", Currency = "EUR", PaymentStatus = "Open", CreatedAt = now };
        db.CourseEnrollments.Add(enrollment);
        db.Events.AddRange(publicEvent, internalEvent,
            new Event { EventId = Guid.NewGuid(), OrganizationId = org, Title = "Versteckt", Visibility = "Group", TargetGroupIds = $"[\"{Guid.NewGuid()}\"]", StartsAt = now, EndsAt = now.AddHours(1) },
            new Event { EventId = Guid.NewGuid(), OrganizationId = otherOrg, Title = "Fremd", Visibility = "Public", StartsAt = now, EndsAt = now.AddHours(1) },
            new Event { EventId = Guid.NewGuid(), OrganizationId = org, Title = "Abgesagt", Visibility = "Public", CancelledAt = now, StartsAt = now, EndsAt = now.AddHours(1) });
        await db.SaveChangesAsync();
        var controller = new CalendarSubscriptionController(db, new EventService(db), new EphemeralDataProtectionProvider())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, accountId.ToString())], "test")) } }
        };
        var publicText = Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(await controller.Public(org, default)).FileContents);
        Assert.Contains("Öffentlich", publicText); Assert.DoesNotContain("Intern", publicText); Assert.DoesNotContain("Fremd", publicText); Assert.DoesNotContain("Abgesagt", publicText); Assert.DoesNotContain("Tanzkurs", publicText);
        var result = Assert.IsType<OkObjectResult>(await controller.Renew(default));
        var path = JsonSerializer.SerializeToElement(result.Value).GetProperty("personalPath").GetString()!;
        var token = path.Split('/')[5];
        Assert.DoesNotContain(token, account.EncryptedCalendarToken!);
        var privateText = Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(await controller.Personal(accountId, token, default)).FileContents);
        Assert.Contains("Öffentlich", privateText); Assert.Contains("Intern", privateText); Assert.Contains("Tanzkurs", privateText); Assert.DoesNotContain("Versteckt", privateText); Assert.DoesNotContain("Abgesagt", privateText);
        enrollment.Status = "Cancelled"; await db.SaveChangesAsync();
        privateText = Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(await controller.Personal(accountId, token, default)).FileContents);
        Assert.DoesNotContain("Tanzkurs", privateText);
        internalEvent.Visibility = "Group"; internalEvent.TargetGroupIds = $"[\"{Guid.NewGuid()}\"]"; await db.SaveChangesAsync();
        privateText = Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(await controller.Personal(accountId, token, default)).FileContents);
        Assert.DoesNotContain("Intern", privateText);
        await controller.Renew(default);
        Assert.IsType<NotFoundResult>(await controller.Personal(accountId, token, default));
        var latest = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await controller.Links(default)).Value).GetProperty("personalPath").GetString()!.Split('/')[5];
        Assert.IsType<NotFoundResult>(await controller.Personal(Guid.NewGuid(), latest, default));
        Assert.IsType<NotFoundResult>(await controller.Personal(accountId, "ungültig", default));
        account.VerifiedAt = null; await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await controller.Personal(accountId, latest, default));
        account.VerifiedAt = now; var memberRow = await db.Members.SingleAsync(); memberRow.IsDeleted = true; await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await controller.Personal(accountId, latest, default));
        memberRow.IsDeleted = false;
        account.IsBlocked = true; await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await controller.Personal(accountId, latest, default));
        account.IsBlocked = false; await db.SaveChangesAsync();
        await controller.Revoke(default);
        Assert.IsType<NotFoundResult>(await controller.Personal(accountId, latest, default));
    }
}
