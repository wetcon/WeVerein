using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Gruppenübersicht, Mitgliederzahlen, Mitgliederlisten und Mitgliedszuordnungen der Hauptnavigation.</summary>
public sealed class MemberGroupsControllerTests
{
    /// <summary>Liefert alle Gruppen mit aktuellen Mitgliederzahlen und die Mitgliederliste der gewählten Gruppe.</summary>
    [Fact]
    public async Task GroupOverviewReturnsCountsAndMemberListsWithinOrganization()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ada = Member(organizationId, "Ada", "Lovelace", 12);
        var grace = Member(organizationId, "Grace", "Hopper", 13);
        var foreign = Member(Guid.NewGuid(), "Fremd", "Mitglied", 99);
        var mainGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true
        };
        var tennis = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Tennis",
            Description = "Sommersport"
        };
        var archive = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Archiv", IsActive = false
        };
        db.Groups.AddRange(mainGroup, tennis, archive);
        db.Members.AddRange(ada, grace, foreign);
        await db.SaveChangesAsync();
        foreach (var member in new[] { ada, grace })
        {
            await MainGroupService.SynchronizeAsync(
                db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        }
        db.GroupAssignments.AddRange(
            Assignment(organizationId, tennis.GroupId, ada.MemberId, today.AddDays(-5), null),
            Assignment(organizationId, tennis.GroupId, grace.MemberId, today.AddDays(10), null),
            Assignment(organizationId, tennis.GroupId, foreign.MemberId, today.AddDays(-5), null),
            new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                GroupId = archive.GroupId, MemberId = ada.MemberId,
                ValidFrom = today.AddDays(-20), ValidUntil = today.AddDays(-10)
            });
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);

        var listResult = await controller.List(CancellationToken.None);
        var groups = Assert.IsAssignableFrom<IReadOnlyList<MemberGroupSummaryResponse>>(
            Assert.IsType<OkObjectResult>(listResult.Result).Value);
        Assert.Equal("Hauptverein", groups[0].Name);
        Assert.Equal(2, groups[0].MemberCount);
        var tennisSummary = groups.Single(group => group.Name == "Tennis");
        Assert.Equal(1, tennisSummary.MemberCount);
        Assert.Equal("Sommersport", tennisSummary.Description);
        Assert.Equal(0, groups.Single(group => group.Name == "Archiv").MemberCount);
        Assert.DoesNotContain(groups, group => group.Name == "Fremd");

        var membersResult = await controller.Members(tennis.GroupId, CancellationToken.None);
        var members = Assert.IsAssignableFrom<IReadOnlyList<GroupMemberResponse>>(
            Assert.IsType<OkObjectResult>(membersResult.Result).Value);
        Assert.Equal(2, members.Count);
        var current = Assert.Single(members, item => item.MemberId == ada.MemberId);
        Assert.Equal("Ada Lovelace", current.PersonName);
        Assert.Equal(12, current.MemberNumber);
        Assert.True(current.IsCurrent);
        var future = Assert.Single(members, item => item.MemberId == grace.MemberId);
        Assert.False(future.IsCurrent);
        Assert.DoesNotContain(members, item => item.MemberId == foreign.MemberId);

        var missing = await controller.Members(Guid.NewGuid(), CancellationToken.None);
        Assert.IsType<NotFoundResult>(missing.Result);
    }

    /// <summary>Ordnet Mitglieder über die Hauptnavigation zu, entfernt sie und schützt Hauptverein sowie Administrierende.</summary>
    [Fact]
    public async Task MainAreaAssignsAndRemovesMembersWhileProtectingMainAndAdministratorAssignments()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var member = Member(organizationId, "Ada", "Lovelace", 1);
        var mainGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true
        };
        var department = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Jugend"
        };
        db.Groups.AddRange(mainGroup, department);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);

        var assignResult = await controller.AssignMember(
            department.GroupId,
            new GroupMemberAssignmentRequest(member.MemberId, new DateOnly(2024, 1, 1)),
            CancellationToken.None);
        var assignment = Assert.IsType<GroupAssignmentResponse>(
            Assert.IsType<OkObjectResult>(assignResult.Result).Value);
        Assert.Equal(member.MemberId, assignment.PersonId);
        Assert.Contains(db.AuditEntries, entry => entry.Action == "GroupAssignmentCreated");

        var removeResult = await controller.RemoveMember(
            department.GroupId, assignment.GroupAssignmentId, CancellationToken.None);
        Assert.IsType<NoContentResult>(removeResult);
        Assert.Single(db.Members);
        Assert.Contains(db.AuditEntries, entry => entry.Action == "GroupAssignmentRemoved");

        var mainAssignment = db.GroupAssignments.Single(item => item.GroupId == mainGroup.GroupId);
        var protectedMain = await controller.RemoveMember(
            mainGroup.GroupId, mainAssignment.GroupAssignmentId, CancellationToken.None);
        var conflict = Assert.IsType<ConflictObjectResult>(protectedMain);
        Assert.Contains("Hauptverein", Assert.IsType<ProblemDetails>(conflict.Value).Title);
        var adminAssignment = new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            GroupId = department.GroupId, AdministratorId = actorId
        };
        db.GroupAssignments.Add(adminAssignment);
        await db.SaveChangesAsync();
        var protectedAdmin = await controller.RemoveMember(
            department.GroupId, adminAssignment.GroupAssignmentId, CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(protectedAdmin);
    }

    /// <summary>Prüft Standard-Betragsart der Gruppe, Auswahl, Änderung und Anzeige am Mitglied.</summary>
    [Fact]
    public async Task GroupContributionTypeIsDefaultedSelectableAndChangeableForMember()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var member = Member(organizationId, "Ada", "Lovelace", 1);
        var mainGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true
        };
        var department = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Jugend"
        };
        var youthFee = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Jugendbeitrag",
            AnnualAmount = 60m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Group",
            IsMandatory = true
        };
        var adultFee = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Erwachsene",
            AnnualAmount = 120m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Group"
        };
        var mainFee = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptbeitrag",
            AnnualAmount = 100m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main"
        };
        department.ContributionGroupId = youthFee.ContributionGroupId;
        youthFee.GroupId = department.GroupId;
        adultFee.GroupId = department.GroupId;
        db.Groups.AddRange(mainGroup, department);
        db.ContributionGroups.AddRange(youthFee, adultFee, mainFee);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);
        var mainUpdated = await service.UpdateGroupAsync(
            organizationId, actorId, mainGroup.GroupId,
            new GroupRequest { ContributionGroupId = mainFee.ContributionGroupId }, CancellationToken.None);
        Assert.Equal(mainFee.ContributionGroupId, mainUpdated!.ContributionGroupId);
        Assert.Equal("Hauptbeitrag", mainUpdated.ContributionGroupName);

        var controller = CreateController(db, organizationId, actorId);
        var assigned = await controller.AssignMember(
            department.GroupId,
            new GroupMemberAssignmentRequest(member.MemberId, new DateOnly(2024, 1, 1)),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(assigned.Result);
        var departmentContribution = await db.ContributionGroupAssignments.SingleAsync(item =>
            item.MemberId == member.MemberId && item.GroupId == department.GroupId);
        Assert.Equal(youthFee.ContributionGroupId, departmentContribution.ContributionGroupId);
        Assert.Equal(60m, departmentContribution.AnnualAmountAtAssignment);
        Assert.DoesNotContain(await db.ContributionGroupAssignments.Where(item =>
            item.MemberId == member.MemberId && item.GroupId == department.GroupId).ToListAsync(),
            item => item.ContributionGroupId == adultFee.ContributionGroupId);

        var changed = await controller.SetContribution(
            department.GroupId, member.MemberId,
            new GroupContributionRequest(adultFee.ContributionGroupId), CancellationToken.None);
        var changedResponse = Assert.IsType<GroupContributionResponse>(
            Assert.IsType<OkObjectResult>(changed.Result).Value);
        Assert.Equal(adultFee.ContributionGroupId, changedResponse.ContributionGroupId);
        Assert.Equal("Erwachsene", changedResponse.ContributionGroupName);
        var updatedDepartment = await db.ContributionGroupAssignments.SingleAsync(item =>
            item.MemberId == member.MemberId && item.GroupId == department.GroupId);
        Assert.Equal(adultFee.ContributionGroupId, updatedDepartment.ContributionGroupId);
        Assert.Equal(120m, updatedDepartment.AnnualAmountAtAssignment);

        var mainContribution = await controller.SetContribution(
            mainGroup.GroupId, member.MemberId,
            new GroupContributionRequest(mainFee.ContributionGroupId), CancellationToken.None);
        Assert.IsType<OkObjectResult>(mainContribution.Result);
        var invalidDepartmentContribution = await controller.SetContribution(
            department.GroupId, member.MemberId,
            new GroupContributionRequest(mainFee.ContributionGroupId), CancellationToken.None);
        Assert.IsNotType<OkObjectResult>(invalidDepartmentContribution.Result);
        var invalidMainContribution = await controller.SetContribution(
            mainGroup.GroupId, member.MemberId,
            new GroupContributionRequest(adultFee.ContributionGroupId), CancellationToken.None);
        Assert.IsNotType<OkObjectResult>(invalidMainContribution.Result);
        var profileController = new MemberProfilesController(db)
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
        var profile = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await profileController.GetMember(member.MemberId, CancellationToken.None)).Result).Value);
        Assert.Equal(mainFee.ContributionGroupId, profile.MainMembership!.ContributionGroupId);
        Assert.Equal("Hauptbeitrag", profile.MainMembership.ContributionGroupName);
        var departmentProfile = Assert.Single(profile.Groups, item => item.GroupId == department.GroupId);
        Assert.Equal(adultFee.ContributionGroupId, departmentProfile.ContributionGroupId);
        Assert.Equal("Erwachsene", departmentProfile.ContributionGroupName);
    }

    /// <summary>Erlaubt die Auswahl importierter, noch unvollständiger Beitragsgruppen für Gruppen und Mitglieder.</summary>
    [Fact]
    public async Task ImportedIncompleteContributionGroupCanBeSelectedForGroupAndMember()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var member = Member(organizationId, "Ada", "Lovelace", 1);
        var mainGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true
        };
        var department = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Import"
        };
        var imported = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Importiert",
            AnnualAmount = null, Currency = "EUR", EntryRule = "FullYear", IsActive = false,
            Scope = "Group", CreatedFromDfbNet = true
        };
        var importedMain = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Importiert Hauptverein",
            AnnualAmount = null, Currency = "EUR", EntryRule = "FullYear", IsActive = false,
            Scope = "Main", CreatedFromDfbNet = true
        };
        db.Groups.AddRange(mainGroup, department);
        db.ContributionGroups.AddRange(imported, importedMain);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
        await db.SaveChangesAsync();
        var service = CreateAdministrationService(db);
        var updated = await service.UpdateGroupAsync(
            organizationId, actorId, department.GroupId,
            new GroupRequest { ContributionGroupId = imported.ContributionGroupId }, CancellationToken.None);
        Assert.Equal(imported.ContributionGroupId, updated!.ContributionGroupId);

        var controller = CreateController(db, organizationId, actorId);
        var assigned = await controller.AssignMember(
            department.GroupId,
            new GroupMemberAssignmentRequest(
                member.MemberId, new DateOnly(2024, 1, 1),
                ContributionGroupId: imported.ContributionGroupId),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(assigned.Result);
        var linked = await db.ContributionGroupAssignments.SingleAsync(item =>
            item.MemberId == member.MemberId && item.GroupId == department.GroupId);
        Assert.Equal(imported.ContributionGroupId, linked.ContributionGroupId);
        Assert.Null(linked.AnnualAmountAtAssignment);

        var mainSelected = await controller.SetContribution(
            mainGroup.GroupId, member.MemberId,
            new GroupContributionRequest(importedMain.ContributionGroupId), CancellationToken.None);
        Assert.IsType<OkObjectResult>(mainSelected.Result);
    }

    /// <summary>Übernimmt den Importbeitrag einmalig und schützt eine spätere manuelle Beitragsänderung vor erneuter Übernahme.</summary>
    [Fact]
    public async Task FirstProfileAccessDerivesMissingMainContributionOnceFromImportedData()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var member = Member(organizationId, "Ada", "Lovelace", 1);
        var mainGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true
        };
        var department = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Tennis"
        };
        var mainFee = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptbeitrag",
            AnnualAmount = 120m, Currency = "EUR", EntryRule = "FullYear", IsActive = false, Scope = "Main"
        };
        db.Groups.AddRange(mainGroup, department);
        db.ContributionGroups.Add(mainFee);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None,
            initializeContribution: false);
        db.DfbNetImportSources.Add(new DfbNetImportSource
        {
            DfbNetImportSourceId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = member.MemberId,
            ExternalNumber = "42", ImportedAt = DateTimeOffset.UtcNow,
            SourceData = "{\"Abteilung_1\":\"Hauptverein\",\"Beitragsbezeichnung_1_1\":\"Hauptbeitrag\"}"
        });
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = member.MemberId, GroupId = null,
            ContributionGroupId = mainFee.ContributionGroupId, ValidFrom = new DateOnly(2020, 1, 1),
            AnnualAmountAtAssignment = 120m, EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR"
        });
        await db.SaveChangesAsync();
        var profiles = new MemberProfilesController(db)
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

        var first = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await profiles.GetMember(member.MemberId, CancellationToken.None)).Result).Value);
        Assert.Equal(mainFee.ContributionGroupId, first.MainMembership!.ContributionGroupId);
        Assert.Equal("Hauptbeitrag", first.MainMembership.ContributionGroupName);
        var mainAssignments = await db.ContributionGroupAssignments
            .Where(item => item.MemberId == member.MemberId && item.GroupId == mainGroup.GroupId).ToListAsync();
        Assert.Single(mainAssignments);
        Assert.Equal(mainFee.ContributionGroupId, (await db.Groups.SingleAsync(item => item.GroupId == mainGroup.GroupId)).ContributionGroupId);
        Assert.Contains(db.AuditEntries, entry => entry.Action == "ImportedContributionsDerived");

        var second = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await profiles.GetMember(member.MemberId, CancellationToken.None)).Result).Value);
        Assert.Equal("Hauptbeitrag", second.MainMembership!.ContributionGroupName);
        Assert.Single(await db.ContributionGroupAssignments
            .Where(item => item.MemberId == member.MemberId && item.GroupId == mainGroup.GroupId).ToListAsync());

        var freeFee = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Freies Familienmitglied",
            AnnualAmount = 0m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main"
        };
        db.ContributionGroups.Add(freeFee);
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);
        var updated = await controller.SetContribution(mainGroup.GroupId, member.MemberId,
            new GroupContributionRequest(freeFee.ContributionGroupId), CancellationToken.None);
        Assert.IsType<OkObjectResult>(updated.Result);

        var afterChange = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await profiles.GetMember(member.MemberId, CancellationToken.None)).Result).Value);
        Assert.Equal(freeFee.ContributionGroupId, afterChange.MainMembership!.ContributionGroupId);
        var onlyAssignment = await db.ContributionGroupAssignments.SingleAsync(item => item.MemberId == member.MemberId);
        Assert.Equal(freeFee.ContributionGroupId, onlyAssignment.ContributionGroupId);
        Assert.Equal(0m, onlyAssignment.AnnualAmountAtAssignment);

        // Der unbefristete Importbeitrag würde auch eine bereits vorgemerkte Zuordnung überlappen.
        var nextYear = new DateOnly(DateTime.UtcNow.Year + 1, 1, 1);
        onlyAssignment.ValidFrom = nextYear;
        await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>((await profiles.GetMember(member.MemberId, CancellationToken.None)).Result);
        var scheduled = await db.ContributionGroupAssignments.SingleAsync(item => item.MemberId == member.MemberId);
        Assert.Equal(freeFee.ContributionGroupId, scheduled.ContributionGroupId);
        Assert.Equal(nextYear, scheduled.ValidFrom);
    }

    /// <summary>Ermittelt beim ersten Profilzugriff fehlende Beitragsgruppen für alle Abteilungen aus Importdaten.</summary>
    [Fact]
    public async Task FirstProfileAccessDerivesDepartmentContributionsFromImportedData()
    {
        await using var db = CreateDatabase();
        var (organizationId, actorId) = await SeedOrganizationAndAdministratorAsync(db);
        var member = Member(organizationId, "Ada", "Lovelace", 1);
        var mainGroup = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true
        };
        var department = new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Fußball"
        };
        var mainFee = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Hauptbeitrag",
            AnnualAmount = 120m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main"
        };
        var departmentFee = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Fußballbeitrag",
            AnnualAmount = 60m, Currency = "EUR", EntryRule = "FullYear", IsActive = false, Scope = "Group"
        };
        db.Groups.AddRange(mainGroup, department);
        db.ContributionGroups.AddRange(mainFee, departmentFee);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        await MainGroupService.SynchronizeAsync(
            db, organizationId, member.MemberId, new DateOnly(2020, 1, 1), null, CancellationToken.None,
            initializeContribution: false);
        db.GroupAssignments.Add(new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            GroupId = department.GroupId, MemberId = member.MemberId, ValidFrom = new DateOnly(2021, 1, 1)
        });
        db.DfbNetImportSources.Add(new DfbNetImportSource
        {
            DfbNetImportSourceId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = member.MemberId,
            ExternalNumber = "42", ImportedAt = DateTimeOffset.UtcNow,
            SourceData = "{\"Abteilung_1\":\"Hauptverein\",\"Abteilungseintritt_1\":\"01.01.2020\",\"Beitragsbezeichnung_1_1\":\"Hauptbeitrag\",\"Beitragsstart_1_1\":\"01.01.2020\",\"Abteilung_2\":\"Fußball\",\"Abteilungseintritt_2\":\"01.01.2021\",\"Beitragsbezeichnung_2_1\":\"Fußballbeitrag\",\"Beitragsstart_2_1\":\"01.01.2021\"}"
        });
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = member.MemberId, GroupId = null,
            ContributionGroupId = departmentFee.ContributionGroupId, ValidFrom = new DateOnly(2021, 1, 1),
            AnnualAmountAtAssignment = 60m, EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR"
        });
        await db.SaveChangesAsync();
        var profiles = new MemberProfilesController(db)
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

        var profile = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await profiles.GetMember(member.MemberId, CancellationToken.None)).Result).Value);
        Assert.Equal(mainFee.ContributionGroupId, profile.MainMembership!.ContributionGroupId);
        var group = Assert.Single(profile.Groups, item => item.GroupId == department.GroupId);
        Assert.Equal(departmentFee.ContributionGroupId, group.ContributionGroupId);
        Assert.Equal("Fußballbeitrag", group.ContributionGroupName);
        Assert.Equal(mainFee.ContributionGroupId,
            (await db.Groups.SingleAsync(item => item.GroupId == mainGroup.GroupId)).ContributionGroupId);
        Assert.Equal(departmentFee.ContributionGroupId,
            (await db.Groups.SingleAsync(item => item.GroupId == department.GroupId)).ContributionGroupId);
        var linked = await db.ContributionGroupAssignments.Where(item => item.MemberId == member.MemberId).ToListAsync();
        Assert.Equal(2, linked.Count);
        Assert.All(linked, item => Assert.NotEqual(Guid.Empty, item.GroupId));
    }

    /// <summary>Erstellt eine In-Memory-Datenbank für Gruppentests.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    /// <summary>Erstellt einen Controller mit Sitzungskontext für Organisation und Akteur.</summary>
    private static MemberGroupsController CreateController(
        WeVereinDbContext db, Guid organizationId, Guid actorId) =>
        new(CreateAdministrationService(db), new ContributionService(db))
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

    /// <summary>Erstellt einen Administrationsdienst mit In-Memory-Abhängigkeiten.</summary>
    private static AdministrationService CreateAdministrationService(WeVereinDbContext db)
    {
        var identityOptions = new IdentityOptions();
        identityOptions.Password.RequiredLength = 8;
        identityOptions.Password.RequireDigit = false;
        identityOptions.Password.RequireLowercase = false;
        identityOptions.Password.RequireUppercase = false;
        identityOptions.Password.RequireNonAlphanumeric = false;
        var store = new UserStore<Administrator, IdentityRole<Guid>, WeVereinDbContext, Guid>(db);
        var userManager = new UserManager<Administrator>(
            store,
            Options.Create(identityOptions),
            new PasswordHasher<Administrator>(),
            [new UserValidator<Administrator>()],
            [new PasswordValidator<Administrator>()],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<Administrator>>.Instance);
        return new AdministrationService(db, userManager, new EphemeralDataProtectionProvider());
    }

    /// <summary>Legt Organisation und aktives Administrationskonto an.</summary>
    private static async Task<(Guid OrganizationId, Guid ActorId)> SeedOrganizationAndAdministratorAsync(
        WeVereinDbContext db)
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId, Name = "Testverein", TimeZone = "UTC",
            CreatedAt = DateTimeOffset.UtcNow
        });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            NormalizedUserName = "ADMIN@EXAMPLE.INVALID", Email = "admin@example.invalid",
            NormalizedEmail = "ADMIN@EXAMPLE.INVALID", EmailConfirmed = true, Status = "Active"
        });
        await db.SaveChangesAsync();
        return (organizationId, actorId);
    }

    /// <summary>Erstellt ein Mitglied mit Nummer und optionalem Namen.</summary>
    private static Member Member(Guid organizationId, string firstName, string lastName, long memberNumber) => new()
    {
        MemberId = Guid.NewGuid(), OrganizationId = organizationId, MemberType = "Person",
        FirstName = firstName, LastName = lastName, MemberNumber = memberNumber, Status = "Active",
        EntryDate = new DateOnly(2020, 1, 1)
    };

    /// <summary>Erstellt eine Gruppenzuordnung mit Gültigkeitszeitraum.</summary>
    private static GroupAssignment Assignment(
        Guid organizationId, Guid groupId, Guid memberId, DateOnly? validFrom, DateOnly? validUntil) => new()
    {
        GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId,
        MemberId = memberId, ValidFrom = validFrom, ValidUntil = validUntil
    };
}
