using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Inhalt, Zugriffsschutz und öffentliche Gültigkeitsprüfung des digitalen Mitgliedsausweises.</summary>
public sealed class MembershipCardTests
{
    /// <summary>Liefert nur die eigenen Ausweisdaten und lässt fremde Konten unberührt.</summary>
    [Fact]
    public async Task OwnCardContainsOnlyOwnData()
    {
        await using var db = CreateDatabase();
        var (organizationId, _, accountId) = await SeedAsync(db, "Active");
        db.OrganizationLogos.Add(new OrganizationLogo
        {
            OrganizationId = organizationId, ContentType = "image/png", ImageData = [137, 80, 78, 71]
        });
        await db.SaveChangesAsync();

        var controller = OwnController(db, accountId);
        var card = CardOf(await controller.Get(default));

        Assert.StartsWith("data:image/png;base64,", card.LogoDataUrl);
        Assert.Equal("Testverein", card.OrganizationName);
        Assert.Equal("Anna Becker", card.DisplayName);
        Assert.Equal(1248, card.MemberNumber);
        Assert.True(card.Active);
        Assert.Equal(new DateOnly(2021, 5, 12), card.EntryDate);
        Assert.Equal(new DateOnly(DateTime.UtcNow.Year, 12, 31), card.ValidUntil);
        Assert.StartsWith("ausweis/", card.VerificationUrl);
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());

        Assert.IsType<UnauthorizedResult>((await OwnController(db, Guid.NewGuid()).Get(default)).Result);

        var otherMemberId = Guid.NewGuid();
        db.Members.Add(new Member
        {
            MemberId = otherMemberId, OrganizationId = organizationId, MemberType = "Person",
            FirstName = "Bruno", LastName = "Klein", Status = "Active", MemberNumber = 7
        });
        var otherAccountId = Guid.NewGuid();
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = otherAccountId, OrganizationId = organizationId, MemberId = otherMemberId,
            Email = "bruno@example.invalid", NormalizedEmail = "BRUNO@EXAMPLE.INVALID"
        });
        await db.SaveChangesAsync();
        var otherCard = CardOf(await OwnController(db, otherAccountId).Get(default));
        Assert.Equal("Bruno Klein", otherCard.DisplayName);
        Assert.Equal(7, otherCard.MemberNumber);
    }

    /// <summary>Zeigt für ausgetretene Mitglieder keinen QR-Code und einen neutralen Status.</summary>
    [Fact]
    public async Task EndedMembershipHasNoVerificationUrl()
    {
        await using var db = CreateDatabase();
        var (_, _, accountId) = await SeedAsync(db, "Former");

        var card = CardOf(await OwnController(db, accountId).Get(default));

        Assert.False(card.Active);
        Assert.Null(card.VerificationUrl);
    }

    /// <summary>Prüft den Status bei jeder Anfrage neu und verbirgt unbekannte oder gelöschte Ausweise.</summary>
    [Fact]
    public async Task VerificationReflectsCurrentStatus()
    {
        await using var db = CreateDatabase();
        var (_, memberId, accountId) = await SeedAsync(db, "Active");
        var protection = new EphemeralDataProtectionProvider();
        var service = new MembershipCardService(db, protection, TimeProvider.System, NullLogger<MembershipCardService>.Instance);
        var card = CardOf(await new MemberMembershipCardController(service) { ControllerContext = Context(accountId) }.Get(default));
        var token = TokenOf(card);

        var publicController = new PublicMembershipCardController(service) { ControllerContext = Context(accountId) };
        var valid = Verified(await publicController.Verify(token, default));
        Assert.True(valid.Active);
        Assert.Equal("Anna Becker", valid.DisplayName);
        Assert.Equal(1248, valid.MemberNumber);
        Assert.Equal("Testverein", valid.OrganizationName);
        Assert.Equal(new DateOnly(DateTime.UtcNow.Year, 12, 31), valid.ValidUntil);
        Assert.Equal("no-store", publicController.Response.Headers.CacheControl.ToString());
        Assert.Equal("noindex", publicController.Response.Headers["X-Robots-Tag"].ToString());

        var member = await db.Members.SingleAsync(item => item.MemberId == memberId);
        member.Status = "Former";
        await db.SaveChangesAsync();
        Assert.False(Verified(await publicController.Verify(token, default)).Active);

        Assert.IsType<NotFoundResult>((await publicController.Verify("ungueltig", default)).Result);
        Assert.IsType<NotFoundResult>((await publicController.Verify(token + "x", default)).Result);

        member.IsDeleted = true;
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>((await publicController.Verify(token, default)).Result);
    }

    /// <summary>Verwirft einen Ausweis-Token, der nicht mit dem Schlüssel des Dienstes erzeugt wurde.</summary>
    [Fact]
    public async Task VerificationRejectsTokenOfOtherProtector()
    {
        await using var db = CreateDatabase();
        var (_, _, accountId) = await SeedAsync(db, "Active");
        var card = CardOf(await OwnController(db, accountId).Get(default));
        var token = TokenOf(card);
        var otherService = new MembershipCardService(db, new EphemeralDataProtectionProvider(),
            TimeProvider.System, NullLogger<MembershipCardService>.Instance);

        Assert.Null(await otherService.VerifyAsync(token, default));
    }

    /// <summary>Legt Verein, Mitglied und Mitgliedskonto für Ausweistests an.</summary>
    private static async Task<(Guid OrganizationId, Guid MemberId, Guid AccountId)> SeedAsync(
        WeVereinDbContext db, string status)
    {
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberNumber = 1248, MemberType = "Person",
            FirstName = "Anna", LastName = "Becker", EntryDate = new DateOnly(2021, 5, 12), Status = status,
            PrimaryEmail = "anna@example.invalid"
        });
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "anna@example.invalid", NormalizedEmail = "ANNA@EXAMPLE.INVALID", VerifiedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return (organizationId, memberId, accountId);
    }

    /// <summary>Erzeugt eine In-Memory-Datenbank für Ausweistests.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    /// <summary>Erzeugt den Ausweisdienst mit flüchtigem Datenschutzschlüssel.</summary>
    private static MembershipCardService CreateService(WeVereinDbContext db) =>
        new(db, new EphemeralDataProtectionProvider(), TimeProvider.System, NullLogger<MembershipCardService>.Instance);

    /// <summary>Erzeugt einen Controllerkontext für die Mitgliedersitzung eines Kontos.</summary>
    private static ControllerContext Context(Guid accountId) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, accountId.ToString())], "test"))
        }
    };

    /// <summary>Liest die Ausweisdaten aus dem Ergebnis des eigenen Ausweis-Endpunkts.</summary>
    private static MemberCardResponse CardOf(ActionResult<MemberCardResponse> result) =>
        Assert.IsType<MemberCardResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);

    /// <summary>Liest die Prüfantwort aus dem Ergebnis des öffentlichen Endpunkts.</summary>
    private static MembershipCardVerificationResponse Verified(
        ActionResult<MembershipCardVerificationResponse> result) =>
        Assert.IsType<MembershipCardVerificationResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);

    /// <summary>Liest den Token aus dem relativen Prüfpfad des Ausweises.</summary>
    private static string TokenOf(MemberCardResponse card) => card.VerificationUrl!.Split('/')[1];

    /// <summary>Erzeugt den Controller für die angemeldete Mitgliedersitzung eines Kontos.</summary>
    private static MemberMembershipCardController OwnController(WeVereinDbContext db, Guid accountId) =>
        new(CreateService(db)) { ControllerContext = Context(accountId) };
}
