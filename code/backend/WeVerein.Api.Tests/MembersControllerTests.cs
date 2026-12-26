using System.Security.Claims;
using System.Text;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

public sealed class MembersControllerTests
{
    /// <summary>Prüft die Suche, Sortierung und Speicherung der sichtbaren Mitgliedsnummernspalte.</summary>
    [Fact]
    public async Task MemberNumberColumnSupportsSearchSortAndPreferences()
    {
        var org = Guid.NewGuid(); var actor = Guid.NewGuid();
        var first = Member(org, firstName: "Ada"); first.MemberNumber = 12;
        var second = Member(org, firstName: "Kim"); second.MemberNumber = 21;
        await using var db = CreateDatabase(first, second);
        var controller = CreateMembersController(db, org);
        var matches = await controller.GetMembers(new MemberListQuery
        {
            Search = "12", VisibleColumns = ["memberNumber"], SortField = "memberNumber"
        }, default);
        Assert.Equal(12, Assert.Single(ReadResponse(matches).Items).MemberNumber);
        var sorted = await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["memberNumber"], SortField = "memberNumber", SortDirection = "desc"
        }, default);
        Assert.Equal(new long?[] { 21, 12 }, ReadResponse(sorted).Items.Select(item => item.MemberNumber));
        var preferences = CreatePreferencesController(db, org, actor);
        Assert.IsType<OkObjectResult>((await preferences.Save(new MemberTablePreferenceRequest(
            ["memberNumber"], "memberNumber", "asc", 25, null), default)).Result);
    }

    /// <summary>Kennzeichnet in der Mitgliederliste Mitglieder mit eigener oder zugeordneter Zahlerrolle.</summary>
    [Fact]
    public async Task ListMarksMembersPayingForOthers()
    {
        var organizationId = Guid.NewGuid();
        var payer = Member(organizationId, firstName: "Zahler", lastName: "Aktiv");
        var flagged = Member(organizationId, firstName: "Zahler", lastName: "Markiert");
        flagged.PaysForOthers = true;
        var dependent = Member(organizationId, firstName: "Kind", lastName: "Abhängig");
        await using var db = CreateDatabase(payer, flagged, dependent);
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment
        {
            OrganizationId = organizationId,
            MemberId = dependent.MemberId,
            PayerMemberId = payer.MemberId
        });
        await db.SaveChangesAsync();
        var controller = CreateMembersController(db, organizationId);
        var result = await controller.GetMembers(new MemberListQuery { VisibleColumns = ["firstName", "lastName"] }, default);
        var items = ReadResponse(result).Items.ToDictionary(item => item.MemberId);
        Assert.True(items[payer.MemberId].PaysForOthers);
        Assert.True(items[flagged.MemberId].PaysForOthers);
        Assert.False(items[dependent.MemberId].PaysForOthers);
    }

    /// <summary>Liefert die Markierung „Keine Bankverbindung“ in der Liste, filtert danach und berücksichtigt sie beim Export.</summary>
    [Fact]
    public async Task ListAndExportRespectNoBankAccountFlag()
    {
        var organizationId = Guid.NewGuid();
        var withoutBank = Member(organizationId, firstName: "Ohne", lastName: "Bank");
        withoutBank.HasNoBankAccount = true;
        var withBank = Member(organizationId, firstName: "Mit", lastName: "Bank");
        await using var db = CreateDatabase(withoutBank, withBank);
        var controller = CreateMembersController(db, organizationId);

        var filtered = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName", "lastName"], HasNoBankAccount = true
        }, default));
        var onlyWithoutBank = Assert.Single(filtered.Items);
        Assert.Equal(withoutBank.MemberId, onlyWithoutBank.MemberId);
        Assert.True(onlyWithoutBank.HasNoBankAccount);

        var all = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName", "lastName"]
        }, default));
        Assert.False(all.Items.Single(item => item.MemberId == withBank.MemberId).HasNoBankAccount);

        var exportRequest = new MemberExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName"], HasNoBankAccount = true },
            [withoutBank.MemberId, withBank.MemberId], ["firstName"]);
        var export = Assert.IsType<FileStreamResult>(await controller.Export(exportRequest, default));
        await using var stream = export.FileStream;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var csv = await reader.ReadToEndAsync();
        Assert.Contains("Ohne", csv);
        Assert.DoesNotContain("Mit", csv);
    }

    [Fact]
    public async Task Search_UsesOnlyVisibleColumns()
    {
        var organizationId = Guid.NewGuid();
        await using var dbContext = CreateDatabase(
            Member(organizationId, firstName: "Ada", lastName: "Lovelace"));
        var controller = CreateMembersController(dbContext, organizationId);

        var hiddenColumnResponse = await controller.GetMembers(
            new MemberListQuery { Search = "Ada", VisibleColumns = ["lastName"] },
            CancellationToken.None);
        var visibleColumnResponse = await controller.GetMembers(
            new MemberListQuery { Search = "Ada", VisibleColumns = ["firstName"] },
            CancellationToken.None);

        Assert.Empty(ReadResponse(hiddenColumnResponse).Items);
        Assert.Single(ReadResponse(visibleColumnResponse).Items);
    }

    [Fact]
    public async Task Filters_MatchAllSelectedValuesWithinCurrentOrganization()
    {
        var organizationId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid();
        await using var dbContext = CreateDatabase(
            Member(organizationId, firstName: "Anna", status: "Active"),
            Member(organizationId, firstName: "Bernd", status: "Former"),
            Member(organizationId, firstName: "Caro", memberType: "Company", status: "Active"),
            Member(otherOrganizationId, firstName: "Dora", status: "Active"));
        var controller = CreateMembersController(dbContext, organizationId);

        var result = await controller.GetMembers(
            new MemberListQuery
            {
                Status = ["Active", "Former"],
                MemberType = ["Person"]
            },
            CancellationToken.None);

        var members = ReadResponse(result).Items;
        Assert.Equal(2, members.Count);
        Assert.DoesNotContain(members, member => member.FirstName is "Caro" or "Dora");
    }

    /// <summary>Exportiert ausschließlich ausgewählte, gefilterte Vereinsmitglieder und erlaubte Felder.</summary>
    [Fact]
    public async Task ExportRespectsSelectionFiltersOrganizationAndFields()
    {
        var organizationId = Guid.NewGuid();
        var included = Member(organizationId, firstName: "=Anna", lastName: "Auswahl");
        included.BirthDate = new DateOnly(2000, 1, 2);
        included.Address = new MemberAddress { Street = "Weg 1", City = "Ort", PostalCode = "12345" };
        var filtered = Member(organizationId, firstName: "Bernd", lastName: "Andere");
        var foreign = Member(Guid.NewGuid(), firstName: "Fremd", lastName: "Auswahl");
        await using var db = CreateDatabase(included, filtered, foreign);
        var controller = CreateMembersController(db, organizationId);
        var request = new MemberExportRequest(new MemberListQuery { Search = "Auswahl", VisibleColumns = ["lastName"] },
            [included.MemberId, filtered.MemberId, foreign.MemberId], ["firstName", "birthDate", "addressStreet"]);
        var result = Assert.IsType<FileStreamResult>(await controller.Export(request, default));
        await using var stream = result.FileStream;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var csv = await reader.ReadToEndAsync();
        Assert.Contains("\"'=Anna\"", csv);
        Assert.Contains("\"2000-01-02\"", csv);
        Assert.Contains("\"Weg 1\"", csv);
        Assert.DoesNotContain("Bernd", csv);
        Assert.DoesNotContain("Fremd", csv);
        Assert.DoesNotContain("lastName", csv);
        var rejected = await controller.Export(request with { Fields = ["IBAN"] }, default);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(rejected).Value);
    }

    [Fact]
    public async Task SortsAndPaginatesTheFilteredResult()
    {
        var organizationId = Guid.NewGuid();
        await using var dbContext = CreateDatabase(
            Member(organizationId, firstName: "Anna", lastName: "Zorn"),
            Member(organizationId, firstName: "Bernd", lastName: "Adler"),
            Member(organizationId, firstName: "Caro", lastName: "Meyer"));
        var controller = CreateMembersController(dbContext, organizationId);

        var result = await controller.GetMembers(
            new MemberListQuery
            {
                SortField = "lastName",
                SortDirection = "asc",
                Page = 2,
                PageSize = 1
            },
            CancellationToken.None);

        var response = ReadResponse(result);
        Assert.Equal(3, response.TotalCount);
        Assert.Equal("Meyer", Assert.Single(response.Items).LastName);
    }

    [Fact]
    public async Task RejectsSortingByAHiddenColumn()
    {
        var organizationId = Guid.NewGuid();
        await using var dbContext = CreateDatabase(Member(organizationId, firstName: "Ada"));
        var controller = CreateMembersController(dbContext, organizationId);

        var result = await controller.GetMembers(
            new MemberListQuery
            {
                VisibleColumns = ["firstName"],
                SortField = "lastName"
            },
            CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result.Result);
        var problem = Assert.IsType<ValidationProblemDetails>(response.Value);
        Assert.Contains(nameof(MemberListQuery.SortField), problem.Errors.Keys);
    }

    [Fact]
    public async Task SavesAndRestoresPreferencesPerAdministrator()
    {
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        await using var dbContext = CreateDatabase();
        var controller = CreatePreferencesController(dbContext, organizationId, administratorId);

        var saveResult = await controller.Save(
            new MemberTablePreferenceRequest(
                ["firstName", "status"],
                "firstName",
                "desc",
                50,
                "firstName"),
            CancellationToken.None);
        var getResult = await controller.Get(CancellationToken.None);

        var saved = Assert.IsType<OkObjectResult>(saveResult.Result).Value;
        Assert.IsType<MemberTablePreferenceResponse>(saved);
        var restored = Assert.IsType<MemberTablePreferenceResponse>(
            Assert.IsType<OkObjectResult>(getResult.Result).Value);
        Assert.Equal(new[] { "firstName", "status" }, restored.VisibleColumns);
        Assert.Equal("firstName", restored.SortField);
        Assert.Equal("desc", restored.SortDirection);
        Assert.Equal(50, restored.PageSize);
        Assert.Equal("firstName", restored.FrozenColumn);

        var otherAdministrator = CreatePreferencesController(dbContext, organizationId, Guid.NewGuid());
        var otherPreference = Assert.IsType<MemberTablePreferenceResponse>(
            Assert.IsType<OkObjectResult>((await otherAdministrator.Get(CancellationToken.None)).Result).Value);
        Assert.Equal(new[] { "firstName", "lastName", "primaryEmail", "status" }, otherPreference.VisibleColumns);
        Assert.Equal(25, otherPreference.PageSize);
    }

    /// <summary>Entfernt die nicht mehr verfügbare Spalte Verein/Firma aus Standardwerten, gespeicherten Einstellungen und Anfragen.</summary>
    [Fact]
    public async Task CompanyNameIsNotAvailableAsMemberListColumn()
    {
        var organizationId = Guid.NewGuid();
        var administratorId = Guid.NewGuid();
        await using var dbContext = CreateDatabase();
        dbContext.MemberTablePreferences.Add(new MemberTablePreference
        {
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            VisibleColumns = "[\"firstName\",\"companyName\",\"status\"]",
            SortField = "companyName",
            SortDirection = "desc",
            PageSize = 25,
            FrozenColumn = "companyName"
        });
        await dbContext.SaveChangesAsync();
        var preferences = CreatePreferencesController(dbContext, organizationId, administratorId);

        var loaded = Assert.IsType<MemberTablePreferenceResponse>(
            Assert.IsType<OkObjectResult>((await preferences.Get(CancellationToken.None)).Result).Value);
        Assert.Equal(new[] { "firstName", "status" }, loaded.VisibleColumns);
        Assert.Equal("firstName", loaded.SortField);
        Assert.Null(loaded.FrozenColumn);

        var save = await preferences.Save(
            new MemberTablePreferenceRequest(["companyName"], "companyName", "asc", 25, null),
            CancellationToken.None);
        var saveError = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(save.Result).Value);
        Assert.Contains(nameof(MemberTablePreferenceRequest.VisibleColumns), saveError.Errors.Keys);

        var members = CreateMembersController(dbContext, organizationId);
        var list = await members.GetMembers(new MemberListQuery { VisibleColumns = ["companyName"] }, CancellationToken.None);
        var listError = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(list.Result).Value);
        Assert.Contains(nameof(MemberListQuery.VisibleColumns), listError.Errors.Keys);
    }

    /// <summary>Filtert die Mitgliederliste nach Zugangsstatus und berücksichtigt diesen Filter auch beim Export.</summary>
    [Fact]
    public async Task FiltersMembersByAccessStatusAndExportsMatchingMembers()
    {
        var organizationId = Guid.NewGuid();
        var noAccount = Member(organizationId, firstName: "Kein", lastName: "Zugang");
        var invitationRequired = Member(organizationId, firstName: "Offen", lastName: "Zugang");
        var invited = Member(organizationId, firstName: "Eingeladen", lastName: "Zugang");
        var active = Member(organizationId, firstName: "Aktiv", lastName: "Zugang");
        var blocked = Member(organizationId, firstName: "Gesperrt", lastName: "Zugang");
        var former = Member(organizationId, firstName: "Ehemalig", lastName: "Zugang", status: "Former");
        await using var db = CreateDatabase(noAccount, invitationRequired, invited, active, blocked, former);
        db.MemberAccounts.AddRange(
            Account(organizationId, invitationRequired.MemberId, "offen@example.invalid"),
            Account(organizationId, invited.MemberId, "eingeladen@example.invalid", invitationHash: "INVITE"),
            Account(organizationId, active.MemberId, "aktiv@example.invalid", verifiedAt: DateTimeOffset.UtcNow),
            Account(organizationId, blocked.MemberId, "gesperrt@example.invalid", blocked: true));
        await db.SaveChangesAsync();
        var controller = CreateMembersController(db, organizationId);

        var withoutActive = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName", "lastName"], AccessStatus = "WithoutActiveAccess"
        }, default));
        Assert.Equal(new[] { noAccount.MemberId, invitationRequired.MemberId, invited.MemberId, former.MemberId }.OrderBy(id => id),
            withoutActive.Items.Select(item => item.MemberId).OrderBy(id => id));
        var activeOnly = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName", "lastName"], AccessStatus = "WithoutActiveAccess", Status = ["Active"]
        }, default));
        Assert.Equal(new[] { noAccount.MemberId, invitationRequired.MemberId, invited.MemberId }.OrderBy(id => id),
            activeOnly.Items.Select(item => item.MemberId).OrderBy(id => id));
        Assert.Equal(new[] { invitationRequired.MemberId }, ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AccessStatus = "InvitationRequired"
        }, default)).Items.Select(item => item.MemberId));
        Assert.Equal(new[] { invited.MemberId }, ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AccessStatus = "Invited"
        }, default)).Items.Select(item => item.MemberId));
        Assert.Equal(new[] { active.MemberId }, ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AccessStatus = "Active"
        }, default)).Items.Select(item => item.MemberId));
        Assert.Equal(new[] { blocked.MemberId }, ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AccessStatus = "Blocked"
        }, default)).Items.Select(item => item.MemberId));
        Assert.Equal(new[] { noAccount.MemberId, former.MemberId }.OrderBy(id => id), ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AccessStatus = "NoAccount"
        }, default)).Items.Select(item => item.MemberId).OrderBy(id => id));
        Assert.Equal(new[] { noAccount.MemberId }, ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], AccessStatus = "NoAccount", Status = ["Active"]
        }, default)).Items.Select(item => item.MemberId));

        var export = Assert.IsType<FileStreamResult>(await controller.Export(new MemberExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName", "lastName"], AccessStatus = "WithoutActiveAccess" },
            null, ["firstName"], SelectAll: true), default));
        await using var stream = export.FileStream;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var csv = await reader.ReadToEndAsync();
        Assert.Contains("Kein", csv);
        Assert.Contains("Offen", csv);
        Assert.Contains("Eingeladen", csv);
        Assert.Contains("Ehemalig", csv);
        Assert.DoesNotContain("Aktiv", csv);
        Assert.DoesNotContain("Gesperrt", csv);

        var invalid = await controller.GetMembers(new MemberListQuery { AccessStatus = "Unbekannt" }, default);
        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value);
        Assert.Contains(nameof(MemberListQuery.AccessStatus), problem.Errors.Keys);
    }

    private static MemberAccount Account(Guid organizationId, Guid memberId, string email, string? invitationHash = null,
        DateTimeOffset? verifiedAt = null, bool blocked = false) =>
        new()
        {
            MemberAccountId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            InvitationHash = invitationHash,
            VerifiedAt = verifiedAt,
            IsBlocked = blocked
        };

    private static WeVereinDbContext CreateDatabase(params Member[] members)
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var dbContext = new WeVereinDbContext(options);
        dbContext.Members.AddRange(members);
        dbContext.SaveChanges();
        return dbContext;
    }

    private static MembersController CreateMembersController(
        WeVereinDbContext dbContext,
        Guid organizationId)
    {
        var controller = new MembersController(dbContext, new MemberXmlExportService(dbContext));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = CreateHttpContext(organizationId, Guid.NewGuid())
        };
        return controller;
    }

    private static MemberTablePreferencesController CreatePreferencesController(
        WeVereinDbContext dbContext,
        Guid organizationId,
        Guid administratorId)
    {
        var controller = new MemberTablePreferencesController(dbContext);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = CreateHttpContext(organizationId, administratorId)
        };
        return controller;
    }

    private static DefaultHttpContext CreateHttpContext(Guid organizationId, Guid administratorId)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim("organization_id", organizationId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
            new Claim("permission", "members.read")
        ], "test");
        return new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
    }

    private static Member Member(
        Guid organizationId,
        string? firstName = null,
        string? lastName = null,
        string memberType = "Person",
        string status = "Active") =>
        new()
        {
            MemberId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberType = memberType,
            FirstName = firstName,
            LastName = lastName,
            Status = status
        };

    private static MemberListResponse ReadResponse(ActionResult<MemberListResponse> result) =>
        Assert.IsType<MemberListResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
}
