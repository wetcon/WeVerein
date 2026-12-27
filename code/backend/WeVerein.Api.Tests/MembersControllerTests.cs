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

    /// <summary>Filtert Mitglieder nach gültiger Gruppenzuordnung am heutigen Tag, Organisation und Status.</summary>
    [Fact]
    public async Task FiltersMembersByCurrentGroupAssignmentAndCombinesWithStatus()
    {
        var organizationId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var mainGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true
        };
        var tennis = new Group { GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Tennis" };
        var youth = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Jugend", ParentGroupId = tennis.GroupId
        };
        var archive = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Archiv", IsActive = false
        };
        var deletedGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Gelöscht", IsDeleted = true
        };
        var foreignGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = otherOrganizationId, Name = "Fremd"
        };
        var ada = Member(organizationId, firstName: "Ada", status: "Active");
        var grace = Member(organizationId, firstName: "Grace", status: "Former");
        var future = Member(organizationId, firstName: "Zukunft");
        var expired = Member(organizationId, firstName: "Abgelaufen");
        var mainMember = Member(organizationId, firstName: "Hauptverein");
        var youthMember = Member(organizationId, firstName: "Untergruppe");
        var archiveMember = Member(organizationId, firstName: "Archiv");
        var foreignMember = Member(otherOrganizationId, firstName: "Fremd");
        var deletedMember = Member(organizationId, firstName: "Gelöscht");
        deletedMember.IsDeleted = true;
        await using var db = CreateDatabase(ada, grace, future, expired, mainMember, youthMember, archiveMember,
            foreignMember, deletedMember);
        db.Groups.AddRange(mainGroup, tennis, youth, archive, deletedGroup, foreignGroup);
        db.GroupAssignments.AddRange(
            Assignment(organizationId, tennis.GroupId, ada.MemberId, today.AddDays(-1), today),
            Assignment(organizationId, tennis.GroupId, grace.MemberId),
            Assignment(organizationId, tennis.GroupId, future.MemberId, today.AddDays(1), null),
            Assignment(organizationId, tennis.GroupId, expired.MemberId, null, today.AddDays(-1)),
            Assignment(organizationId, mainGroup.GroupId, mainMember.MemberId),
            Assignment(organizationId, youth.GroupId, youthMember.MemberId),
            Assignment(organizationId, archive.GroupId, archiveMember.MemberId),
            Assignment(otherOrganizationId, foreignGroup.GroupId, foreignMember.MemberId),
            Assignment(organizationId, tennis.GroupId, deletedMember.MemberId));
        await db.SaveChangesAsync();
        var controller = CreateMembersController(db, organizationId);

        var tennisResult = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], GroupId = tennis.GroupId
        }, default));
        Assert.Equal(new[] { ada.MemberId, grace.MemberId }.OrderBy(id => id),
            tennisResult.Items.Select(item => item.MemberId).OrderBy(id => id));

        var activeTennis = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], GroupId = tennis.GroupId, Status = ["Active"]
        }, default));
        Assert.Equal(new[] { ada.MemberId }, activeTennis.Items.Select(item => item.MemberId));

        var mainResult = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], GroupId = mainGroup.GroupId
        }, default));
        Assert.Equal(new[] { mainMember.MemberId }, mainResult.Items.Select(item => item.MemberId));

        var youthResult = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], GroupId = youth.GroupId
        }, default));
        Assert.Equal(new[] { youthMember.MemberId }, youthResult.Items.Select(item => item.MemberId));

        var archiveResult = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], GroupId = archive.GroupId
        }, default));
        Assert.Equal(new[] { archiveMember.MemberId }, archiveResult.Items.Select(item => item.MemberId));

        foreach (var invalidGroupId in new[] { foreignGroup.GroupId, deletedGroup.GroupId, Guid.NewGuid() })
        {
            var invalid = await controller.GetMembers(new MemberListQuery { GroupId = invalidGroupId }, default);
            var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value);
            Assert.Contains(nameof(MemberListQuery.GroupId), problem.Errors.Keys);
        }
    }

    /// <summary>Bestimmt den heutigen Tag für den Gruppenfilter aus der Zeitzone der Organisation.</summary>
    [Fact]
    public async Task GroupFilterUsesOrganizationTimeZoneForToday()
    {
        var utcToday = DateOnly.FromDateTime(DateTime.UtcNow);
        var zone = TimeZoneInfo.GetSystemTimeZones()
            .Select(item => new
            {
                Zone = item,
                Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, item).DateTime)
            })
            .FirstOrDefault(item => item.Today != utcToday);
        Assert.NotNull(zone);
        var organizationId = Guid.NewGuid();
        var group = new Group { GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Tennis" };
        var localMember = Member(organizationId, firstName: "Heute");
        var utcMember = Member(organizationId, firstName: "UTC");
        await using var db = CreateDatabase(localMember, utcMember);
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId, Name = "Verein", TimeZone = zone.Zone.Id
        });
        db.Groups.Add(group);
        db.GroupAssignments.AddRange(
            Assignment(organizationId, group.GroupId, localMember.MemberId, zone.Today, zone.Today),
            Assignment(organizationId, group.GroupId, utcMember.MemberId, utcToday, utcToday));
        await db.SaveChangesAsync();
        var controller = CreateMembersController(db, organizationId);

        var result = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], GroupId = group.GroupId
        }, default));
        Assert.Equal(new[] { localMember.MemberId }, result.Items.Select(item => item.MemberId));
    }

    /// <summary>Wendet den Gruppenfilter auf Export und Alle-Auswahl an und lehnt ungültige Gruppen ab.</summary>
    [Fact]
    public async Task GroupFilterAppliesToExportAndRejectsInvalidGroup()
    {
        var organizationId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var group = new Group { GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Tennis" };
        var foreignGroup = new Group { GroupId = Guid.NewGuid(), OrganizationId = Guid.NewGuid(), Name = "Fremd" };
        var included = Member(organizationId, firstName: "Ada", lastName: "Auswahl");
        var excluded = Member(organizationId, firstName: "Bernd", lastName: "Auswahl");
        await using var db = CreateDatabase(included, excluded);
        db.Groups.AddRange(group, foreignGroup);
        db.GroupAssignments.Add(Assignment(organizationId, group.GroupId, included.MemberId, today.AddDays(-1), null));
        await db.SaveChangesAsync();
        var controller = CreateMembersController(db, organizationId);

        var export = Assert.IsType<FileStreamResult>(await controller.Export(new MemberExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName"], GroupId = group.GroupId },
            null, ["firstName"], SelectAll: true), default));
        await using var stream = export.FileStream;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var csv = await reader.ReadToEndAsync();
        Assert.Contains("Ada", csv);
        Assert.DoesNotContain("Bernd", csv);

        var invalidExport = await controller.Export(new MemberExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName"], GroupId = foreignGroup.GroupId },
            null, ["firstName"], SelectAll: true), default);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalidExport).Value);
        var invalidXmlExport = await controller.ExportXml(new MemberXmlExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName"], GroupId = Guid.NewGuid() },
            null, Confirmed: true, SelectAll: true), default);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalidXmlExport).Value);
    }

    /// <summary>Filtert Mitglieder nach einer oder mehreren Ehrungen (Oder-Verknüpfung), kombiniert Status und prüft den Org-Katalog.</summary>
    [Fact]
    public async Task FiltersMembersByHonorsWithOrSemanticsAndValidatesCatalog()
    {
        var organizationId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid();
        var honorA = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehrenmitglied", FeeExemptionScope = "None"
        };
        var honorB = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehrennadel", FeeExemptionScope = "None",
            IsActive = false
        };
        var foreignHonor = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = otherOrganizationId, Name = "Fremd", FeeExemptionScope = "None"
        };
        var ada = Member(organizationId, firstName: "Ada", status: "Active");
        var grace = Member(organizationId, firstName: "Grace", status: "Former");
        var both = Member(organizationId, firstName: "Beide", status: "Active");
        var none = Member(organizationId, firstName: "Ohne", status: "Active");
        await using var db = CreateDatabase(ada, grace, both, none);
        db.Honors.AddRange(honorA, honorB, foreignHonor);
        db.MemberHonors.AddRange(
            MemberHonor(organizationId, ada.MemberId, honorA.HonorId),
            MemberHonor(organizationId, grace.MemberId, honorB.HonorId),
            MemberHonor(organizationId, both.MemberId, honorA.HonorId),
            MemberHonor(organizationId, both.MemberId, honorB.HonorId));
        await db.SaveChangesAsync();
        var controller = CreateMembersController(db, organizationId);

        var first = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], HonorIds = [honorA.HonorId]
        }, default));
        Assert.Equal(new[] { ada.MemberId, both.MemberId }.OrderBy(id => id),
            first.Items.Select(item => item.MemberId).OrderBy(id => id));

        var second = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], HonorIds = [honorB.HonorId]
        }, default));
        Assert.Equal(new[] { grace.MemberId, both.MemberId }.OrderBy(id => id),
            second.Items.Select(item => item.MemberId).OrderBy(id => id));

        var combined = ReadResponse(await controller.GetMembers(new MemberListQuery
        {
            VisibleColumns = ["firstName"], HonorIds = [honorA.HonorId, honorB.HonorId], Status = ["Former"]
        }, default));
        Assert.Equal(grace.MemberId, Assert.Single(combined.Items).MemberId);

        foreach (var invalidHonorId in new[] { foreignHonor.HonorId, Guid.NewGuid() })
        {
            controller.ModelState.Clear();
            var invalid = await controller.GetMembers(new MemberListQuery { HonorIds = [invalidHonorId] }, default);
            var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalid.Result).Value);
            Assert.Contains(nameof(MemberListQuery.HonorIds), problem.Errors.Keys);
        }

        var export = Assert.IsType<FileStreamResult>(await controller.Export(new MemberExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName"], HonorIds = [honorB.HonorId] },
            null, ["firstName"], SelectAll: true), default));
        await using var stream = export.FileStream;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var csv = await reader.ReadToEndAsync();
        Assert.Contains("Grace", csv);
        Assert.Contains("Beide", csv);
        Assert.DoesNotContain("Ada", csv);
        Assert.DoesNotContain("Ohne", csv);

        var invalidExport = await controller.Export(new MemberExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName"], HonorIds = [foreignHonor.HonorId] },
            null, ["firstName"], SelectAll: true), default);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalidExport).Value);
        var invalidXmlExport = await controller.ExportXml(new MemberXmlExportRequest(
            new MemberListQuery { VisibleColumns = ["firstName"], HonorIds = [Guid.NewGuid()] },
            null, Confirmed: true, SelectAll: true), default);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(invalidXmlExport).Value);
    }

    private static GroupAssignment Assignment(Guid organizationId, Guid groupId, Guid memberId,
        DateOnly? validFrom = null, DateOnly? validUntil = null) =>
        new()
        {
            GroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            GroupId = groupId,
            MemberId = memberId,
            ValidFrom = validFrom,
            ValidUntil = validUntil
        };

    private static MemberHonor MemberHonor(Guid organizationId, Guid memberId, Guid honorId) =>
        new()
        {
            MemberHonorId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            HonorId = honorId
        };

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
