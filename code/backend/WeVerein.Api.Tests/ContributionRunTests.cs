using System.Security.Claims;
using System.Xml.Linq;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Beitragsläufe, Vorabinformationen, SEPA-Dateien und Rückgaben gegen SQLite.</summary>
public sealed class ContributionRunTests
{
    /// <summary>Legt je Mitglied, Beitragsgruppe und Jahr nur eine Forderung an und unterstützt beide Lastschriftmodi.</summary>
    [Fact]
    public async Task RunCreatesSingleClaimsAndSupportsGroupedAndIndividualTransactions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var adult = AddGroup(db, organizationId, "Erwachsene", 120m);
        var youth = AddGroup(db, organizationId, "Jugend", 60m);
        AddAssignment(db, organizationId, memberIds[0], adult, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[0], youth, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[1], adult, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[2], youth, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        AddReadyPayer(db, organizationId, memberIds[1], 1);
        AddReadyPayer(db, organizationId, memberIds[2], 2);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var grouped = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);
        var individual = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerClaim", CollectionDate(), null), default);

        Assert.Equal(runGroup.GroupId, grouped.GroupId);
        Assert.Equal("Fußball", grouped.GroupName);
        Assert.False(grouped.IsMainGroup);
        Assert.Equal(4, grouped.Claims.Count);
        Assert.Equal(4, grouped.Claims.Select(item => item.ContributionClaimId).Distinct().Count());
        Assert.Equal(360m, grouped.TotalAmount);
        Assert.Equal(3, grouped.Transactions.Count);
        var payerTransaction = grouped.Transactions.Single(item => item.PayerMemberId == memberIds[0]);
        Assert.Equal(180m, payerTransaction.Amount);
        Assert.Equal(2, payerTransaction.Claims.Count);
        Assert.Equal(4, individual.Transactions.Count);
        Assert.All(individual.Transactions, item => Assert.Single(item.Claims));
        Assert.Equal(grouped.Claims.Count, individual.Claims.Count);
        Assert.Equal(grouped.Claims.Select(item => item.ContributionClaimId).OrderBy(id => id),
            individual.Claims.Select(item => item.ContributionClaimId).OrderBy(id => id));
    }

    /// <summary>Beschränkt einen Beitragslauf auf die Beiträge der gewählten Abteilung oder des Hauptvereins.</summary>
    [Fact]
    public async Task RunSelectsOnlyContributionsOfSelectedDepartmentOrMainGroup()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 2);
        var year = TestYear();
        var main = AddRunGroup(db, organizationId, "Hauptverein", isMainGroup: true);
        var football = AddRunGroup(db, organizationId, "Fußball");
        var handball = AddRunGroup(db, organizationId, "Handball");
        var tennisWithoutContribution = AddRunGroup(db, organizationId, "Tennis ohne Beitrag");
        var mainFee = AddGroup(db, organizationId, "Hauptbeitrag", 100m, scope: "Main");
        var footballFee = AddGroup(db, organizationId, "Abteilungsbeitrag Fußball", 60m, scope: "Group");
        var handballFee = AddGroup(db, organizationId, "Abteilungsbeitrag Handball", 60m, scope: "Group");
        footballFee.GroupId = football.GroupId;
        handballFee.GroupId = handball.GroupId;
        AddAssignment(db, organizationId, memberIds[0], mainFee, year, main.GroupId);
        AddAssignment(db, organizationId, memberIds[0], footballFee, year, football.GroupId);
        AddAssignment(db, organizationId, memberIds[0], handballFee, year, handball.GroupId);
        AddAssignment(db, organizationId, memberIds[1], footballFee, year, football.GroupId);
        AddAssignment(db, organizationId, memberIds[1], mainFee, year);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        AddReadyPayer(db, organizationId, memberIds[1], 1);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var groups = await service.ListGroupsAsync(organizationId, default);
        Assert.Equal(3, groups.Count);
        Assert.Equal("Hauptverein", groups[0].Name);
        Assert.True(groups[0].IsMainGroup);
        Assert.DoesNotContain(groups, item => item.GroupId == tennisWithoutContribution.GroupId);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(
            organizationId, actorId, new(null, year, "PerPayer", CollectionDate(), null), default));

        var footballRun = await service.CreateAsync(organizationId, actorId,
            new(football.GroupId, year, "PerPayer", CollectionDate(), null), default);
        Assert.Equal(football.GroupId, footballRun.GroupId);
        Assert.Equal("Fußball", footballRun.GroupName);
        Assert.Equal(2, footballRun.Claims.Count);
        Assert.Equal(120m, footballRun.TotalAmount);
        Assert.All(footballRun.Claims, claim => Assert.Equal(football.GroupId, claim.GroupId));

        var handballRun = await service.CreateAsync(organizationId, actorId,
            new(handball.GroupId, year, "PerPayer", CollectionDate(), null), default);
        var handballClaim = Assert.Single(handballRun.Claims);
        Assert.Equal(handball.GroupId, handballClaim.GroupId);
        Assert.Equal(memberIds[0], handballClaim.MemberId);
        Assert.Equal(60m, handballRun.TotalAmount);
        Assert.DoesNotContain(handballClaim.ContributionClaimId,
            footballRun.Claims.Select(claim => claim.ContributionClaimId));

        var mainRun = await service.CreateAsync(organizationId, actorId,
            new(main.GroupId, year, "PerPayer", CollectionDate(), null), default);
        Assert.Equal("Hauptverein", mainRun.GroupName);
        Assert.True(mainRun.IsMainGroup);
        Assert.Equal(2, mainRun.Claims.Count);
        Assert.Equal(200m, mainRun.TotalAmount);
        Assert.All(mainRun.Claims, claim => Assert.Equal(main.GroupId, claim.GroupId));

        var changed = await service.UpdateAsync(organizationId, actorId, handballRun.ContributionRunId,
            new(football.GroupId, null, null, null), default);
        Assert.Equal(football.GroupId, changed!.GroupId);
        Assert.Equal(2, changed.Claims.Count);
        Assert.Equal(120m, changed.TotalAmount);
    }

    /// <summary>Berücksichtigt im Abteilungslauf nur Mitglieder mit einer der Abteilung zugewiesenen Beitragsgruppe.</summary>
    [Fact]
    public async Task GroupRunIncludesOnlyMembersWithAssignedDepartmentContribution()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 3);
        var year = TestYear();
        var football = AddRunGroup(db, organizationId, "Fußball");
        var youth = AddGroup(db, organizationId, "Jugendbeitrag", 60m, scope: "Group");
        var adults = AddGroup(db, organizationId, "Erwachsenenbeitrag", 120m, scope: "Group");
        youth.GroupId = football.GroupId;
        adults.GroupId = football.GroupId;
        foreach (var memberId in memberIds)
        {
            db.GroupAssignments.Add(new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                GroupId = football.GroupId, MemberId = memberId,
                ValidFrom = new DateOnly(year, 1, 1)
            });
        }
        AddAssignment(db, organizationId, memberIds[0], youth, year, football.GroupId);
        AddAssignment(db, organizationId, memberIds[2], adults, year, football.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        AddReadyPayer(db, organizationId, memberIds[2], 2);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var run = await service.CreateAsync(organizationId, actorId,
            new(football.GroupId, year, "PerPayer", CollectionDate(), null), default);

        Assert.Equal(2, run.Claims.Count);
        Assert.Equal(180m, run.TotalAmount);
        Assert.Contains(run.Claims, item => item.MemberId == memberIds[0] && item.ContributionGroupName == "Jugendbeitrag");
        Assert.Contains(run.Claims, item => item.MemberId == memberIds[2] && item.ContributionGroupName == "Erwachsenenbeitrag");
        Assert.DoesNotContain(run.Claims, item => item.MemberId == memberIds[1]);
    }

    /// <summary>Berücksichtigt im Abteilungslauf alle dem Mitglied für die Abteilung zugeordneten Beiträge.</summary>
    [Fact]
    public async Task GroupRunIncludesAllContributionsAssignedToGroup()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 3);
        var year = TestYear();
        var football = AddRunGroup(db, organizationId, "Fußball");
        var defaultFee = AddGroup(db, organizationId, "Fußballstandard", 80m, scope: "Group");
        var extraFeeA = AddGroup(db, organizationId, "Zusatz A", 40m, scope: "Group");
        var extraFeeB = AddGroup(db, organizationId, "Zusatz B", 20m, scope: "Group");
        defaultFee.GroupId = football.GroupId;
        extraFeeA.GroupId = football.GroupId;
        extraFeeB.GroupId = football.GroupId;
        foreach (var memberId in memberIds)
        {
            db.GroupAssignments.Add(new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                GroupId = football.GroupId, MemberId = memberId,
                ValidFrom = new DateOnly(year, 1, 1)
            });
        }
        AddAssignment(db, organizationId, memberIds[0], defaultFee, year, football.GroupId);
        AddAssignment(db, organizationId, memberIds[1], defaultFee, year, football.GroupId);
        AddAssignment(db, organizationId, memberIds[2], extraFeeA, year, football.GroupId);
        AddAssignment(db, organizationId, memberIds[2], extraFeeB, year, football.GroupId);
        foreach (var index in Enumerable.Range(0, memberIds.Length))
            AddReadyPayer(db, organizationId, memberIds[index], index);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var run = await service.CreateAsync(organizationId, actorId,
            new(football.GroupId, year, "PerPayer", CollectionDate(), null), default);

        Assert.Equal(4, run.Claims.Count);
        Assert.Equal(220m, run.TotalAmount);
        Assert.Equal(2, run.Claims.Count(item =>
            item.ContributionGroupName == "Fußballstandard" && item.Amount == 80m));
        Assert.Equal(2, run.Claims.Count(item => item.MemberId == memberIds[2]));
        Assert.Contains(run.Claims, item => item.MemberId == memberIds[2] && item.ContributionGroupName == "Zusatz A");
        Assert.Contains(run.Claims, item => item.MemberId == memberIds[2] && item.ContributionGroupName == "Zusatz B");
    }

    /// <summary>Erzeugt im Hauptverein nur Forderungen für tatsächlich zugeordnete Beitragsgruppen und nicht für alle vorhandenen Tarife.</summary>
    [Fact]
    public async Task MainRunCreatesClaimsOnlyForAssignedContributionGroups()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 3);
        var year = TestYear();
        var main = AddRunGroup(db, organizationId, "Hauptverein", isMainGroup: true);
        var normal = AddGroup(db, organizationId, "Normaltarif", 70m, scope: "Main");
        var family = AddGroup(db, organizationId, "Familien", 120m, scope: "Main");
        var couples = AddGroup(db, organizationId, "Ehepaare", 100m, scope: "Main");
        normal.GroupId = main.GroupId;
        family.GroupId = main.GroupId;
        couples.GroupId = main.GroupId;
        db.GroupAssignments.AddRange(memberIds.Select((memberId, index) => new GroupAssignment
        {
            GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            GroupId = main.GroupId, MemberId = memberId,
            ValidFrom = new DateOnly(year, 1, 1)
        }));
        AddAssignment(db, organizationId, memberIds[0], normal, year, main.GroupId);
        AddAssignment(db, organizationId, memberIds[1], family, year, main.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        AddReadyPayer(db, organizationId, memberIds[1], 1);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var run = await service.CreateAsync(organizationId, actorId,
            new(main.GroupId, year, "PerPayer", CollectionDate(), null), default);

        Assert.Equal(2, run.Claims.Count);
        Assert.Equal(190m, run.TotalAmount);
        Assert.Contains(run.Claims, item => item.MemberId == memberIds[0] && item.ContributionGroupName == "Normaltarif");
        Assert.Contains(run.Claims, item => item.MemberId == memberIds[1] && item.ContributionGroupName == "Familien");
        Assert.DoesNotContain(run.Claims, item => item.ContributionGroupName == "Ehepaare");
        Assert.DoesNotContain(run.Claims, item => item.MemberId == memberIds[2]);
    }

    /// <summary>Verhindert doppelte Einzüge, trennt Dateierstellung von Zahlungseingang und verlangt Freigabe nach Rückgabe.</summary>
    [Fact]
    public async Task ExportDoesNotMarkPaidAndReturnedClaimRequiresApprovalBeforeRetry()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 120m);
        AddAssignment(db, organizationId, memberIds[0], group, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        await db.SaveChangesAsync();
        var sender = new FakeNotificationSender();
        var service = new ContributionRunService(db, sender);
        var first = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);

        var notified = (await service.SendPreNotificationsAsync(organizationId, actorId, first.ContributionRunId, default))!;
        Assert.Equal("Sent", Assert.Single(notified.PreNotifications).Status);
        var exported = (await service.ExportAsync(organizationId, actorId, first.ContributionRunId,
            new(true, false), default))!;
        Assert.Equal("Exported", exported.Status);
        Assert.NotNull(exported.PaymentFile);
        var claim = await db.ContributionClaims.SingleAsync();
        Assert.Equal("Included", claim.Status);
        Assert.Null(claim.PaidAt);
        var file = await service.GetPaymentFileAsync(organizationId, exported.PaymentFile!.PaymentFileId, default);
        Assert.NotNull(file);
        var xml = XDocument.Parse(System.Text.Encoding.UTF8.GetString(file!.Data));
        XNamespace ns = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.02";
        Assert.Equal(ns + "Document", xml.Root!.Name);
        Assert.Equal("1", xml.Descendants(ns + "NbOfTxs").First().Value);
        Assert.Equal("120.00", xml.Descendants(ns + "CtrlSum").First().Value);
        Assert.Equal("DE89370400440532013000", xml.Descendants(ns + "DbtrAcct").Descendants(ns + "IBAN").First().Value);
        Assert.Contains("DE98ZZZ09999999999", xml.Descendants(ns + "CdtrSchmeId").First().Value);
        Assert.Equal("MANDATE-0", xml.Descendants(ns + "MndtId").First().Value);

        var duplicate = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);
        var includedSkip = Assert.Single(duplicate.Claims);
        Assert.False(includedSkip.IncludedInRun);
        Assert.Equal("Bereits in einer Lastschriftdatei enthalten.", includedSkip.SkipReason);
        Assert.Empty(duplicate.Transactions);

        var collected = (await service.ConfirmCollectionAsync(organizationId, actorId, first.ContributionRunId,
            new(true), default))!;
        Assert.Equal("Collected", collected.Status);
        Assert.Equal("Paid", (await db.ContributionClaims.AsNoTracking().SingleAsync()).Status);

        var paidDuplicate = (await service.GetAsync(organizationId, duplicate.ContributionRunId, default))!;
        Assert.Equal("Bereits eingezogen.", Assert.Single(paidDuplicate.Claims).SkipReason);
        Assert.Empty(paidDuplicate.Transactions);

        var returned = (await service.ReturnClaimAsync(organizationId, actorId, first.ContributionRunId,
            claim.ContributionClaimId, new("Konto nicht gedeckt"), default))!;
        var returnedClaim = Assert.Single(returned.Claims);
        Assert.Equal("Failed", returnedClaim.Status);
        Assert.True(returnedClaim.RequiresApproval);
        Assert.Equal("Konto nicht gedeckt", returnedClaim.FailureReason);
        var blocked = (await service.GetAsync(organizationId, duplicate.ContributionRunId, default))!;
        Assert.Equal("Fehlgeschlagener Einzug muss freigegeben werden.", Assert.Single(blocked.Claims).SkipReason);
        Assert.Empty(blocked.Transactions);

        Assert.True(await service.ApproveRetryAsync(organizationId, actorId, claim.ContributionClaimId, default));
        var approved = (await service.GetAsync(organizationId, duplicate.ContributionRunId, default))!;
        Assert.True(Assert.Single(approved.Claims).IncludedInRun);
        Assert.Single(approved.Transactions);
        Assert.Contains(await db.AuditEntries.ToListAsync(), item =>
            item.Action == "ContributionClaimReturned" && item.EntityId == claim.ContributionClaimId &&
            item.ChangeSummary.Contains("Konto nicht gedeckt"));
        Assert.Contains(await db.AuditEntries.ToListAsync(), item =>
            item.Action == "ContributionClaimRetryApproved" && item.EntityId == claim.ContributionClaimId);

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
        var hidden = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await profiles.GetMember(memberIds[0], default)).Result).Value);
        Assert.Empty(hidden.PaymentHistory.Claims);
        Assert.Empty(hidden.PaymentHistory.Payments);
        db.UserClaims.Add(new IdentityUserClaim<Guid>
        {
            UserId = actorId, ClaimType = "permission", ClaimValue = "finance.read"
        });
        await db.SaveChangesAsync();
        var visible = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await profiles.GetMember(memberIds[0], default)).Result).Value);
        Assert.Equal(2, visible.PaymentHistory.Payments.Count);
        Assert.Contains(visible.PaymentHistory.Payments, item =>
            item.Kind == "Charge" && item.Amount == 120m && item.ContributionYear == year);
        Assert.Contains(visible.PaymentHistory.Payments, item =>
            item.Kind == "Return" && item.Reason == "Konto nicht gedeckt");
        Assert.Contains(visible.PaymentHistory.Claims, item =>
            item.ContributionClaimId == claim.ContributionClaimId && item.Status == "Open");
    }

    /// <summary>Schließt Mitglieder mit Markierung „Keine Bankverbindung“ sowie deren abhängige Zahllasten vom Lastschrifteinzug aus.</summary>
    [Fact]
    public async Task PreviewSkipsMembersMarkedWithoutBankAccountAndTheirDependentClaims()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 3);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 100m);
        foreach (var memberId in memberIds) AddAssignment(db, organizationId, memberId, group, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        AddReadyPayer(db, organizationId, memberIds[1], 1);
        db.Members.Single(item => item.MemberId == memberIds[0]).HasNoBankAccount = true;
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment
        {
            OrganizationId = organizationId, MemberId = memberIds[2], PayerMemberId = memberIds[0]
        });
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var run = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);

        Assert.Equal(1, run.IncludedClaimCount);
        Assert.Equal(2, run.SkippedClaimCount);
        Assert.Equal(100m, run.TotalAmount);
        Assert.Equal("Keine Bankverbindung.", run.Claims.Single(item => item.MemberId == memberIds[0]).SkipReason);
        Assert.Equal("Keine Bankverbindung.", run.Claims.Single(item => item.MemberId == memberIds[2]).SkipReason);
        var included = run.Claims.Single(item => item.MemberId == memberIds[1]);
        Assert.True(included.IncludedInRun);
        Assert.Null(included.SkipReason);
        Assert.Equal(memberIds[1], Assert.Single(run.Transactions).PayerMemberId);
    }

    /// <summary>Zeigt Skip-Gründe für Mandat, Bankverbindung, fehlenden Betrag und Altersstaffel und exportiert gültige Beiträge.</summary>
    [Fact]
    public async Task PreviewExplainsSkippedClaimsAndExportsOnlyValidContributions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 6);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 100m);
        var missingAmount = AddGroup(db, organizationId, "Ohne Betrag", null);
        var tiered = AddGroup(db, organizationId, "Staffel", 120m, [
            new ContributionAgeTier { OrganizationId = organizationId, AgeFrom = 0, AgeTo = 15, AnnualAmount = 60m },
            new ContributionAgeTier { OrganizationId = organizationId, AgeFrom = 16, AgeTo = null, AnnualAmount = 120m }
        ]);
        db.Members.Single(item => item.MemberId == memberIds[4]).BirthDate = new DateOnly(year - 10, 6, 1);
        AddAssignment(db, organizationId, memberIds[0], group, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[1], group, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[2], group, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[3], missingAmount, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[4], tiered, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[5], tiered, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        db.MemberBankAccounts.Add(new MemberBankAccount
        {
            MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId,
            PayerMemberId = memberIds[1], Iban = "DE89370400440532013000"
        });
        db.DirectDebitMandates.Add(new DirectDebitMandate
        {
            DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId,
            PayerMemberId = memberIds[2], MandateReference = "MANDATE-2", Status = "Active",
            GrantedAt = new DateOnly(2020, 1, 1)
        });
        AddReadyPayer(db, organizationId, memberIds[4], 4);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var run = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);

        Assert.Equal(2, run.IncludedClaimCount);
        Assert.Equal(3, run.SkippedClaimCount);
        Assert.Equal(1, run.HintClaimCount);
        var tieredClaim = run.Claims.Single(item => item.MemberId == memberIds[4]);
        Assert.True(tieredClaim.IncludedInRun);
        Assert.Equal(60m, tieredClaim.Amount);
        Assert.Equal(0, tieredClaim.AgeTier!.AgeFrom);
        Assert.Equal(15, tieredClaim.AgeTier.AgeTo);
        Assert.Equal("Kein gültiges Mandat.", run.Claims.Single(item => item.MemberId == memberIds[1]).SkipReason);
        Assert.Equal("Keine verwendbare Bankverbindung.", run.Claims.Single(item => item.MemberId == memberIds[2]).SkipReason);
        var missingAmountClaim = run.Claims.Single(item => item.MemberId == memberIds[3]);
        Assert.Null(missingAmountClaim.SkipReason);
        Assert.Contains("Kein Jahresbetrag hinterlegt", missingAmountClaim.Hint);
        Assert.False(missingAmountClaim.IncludedInRun);
        Assert.Equal("Geburtsdatum fehlt für Altersstaffel.", run.Claims.Single(item => item.MemberId == memberIds[5]).SkipReason);

        var notified = (await service.SendPreNotificationsAsync(organizationId, actorId, run.ContributionRunId, default))!;
        Assert.Equal(6, notified.PreNotifications.Count);
        Assert.All(notified.PreNotifications, item => Assert.Equal("Sent", item.Status));
        var exported = (await service.ExportAsync(organizationId, actorId, run.ContributionRunId,
            new(true, false), default))!;
        Assert.Equal(2, exported.PaymentFile!.TransactionCount);
        Assert.Equal(160m, exported.PaymentFile.TotalAmount);
        Assert.Equal(2, (await db.ContributionClaims.Where(item => item.Status == "Included").ToListAsync()).Count);
    }

    /// <summary>Zeigt einen Nullbetrag als Hinweis und zählt ihn nicht als Fehler oder übersprungenen Beitrag.</summary>
    [Fact]
    public async Task ZeroAmountClaimIsShownAsHint()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 1);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Beitragsfrei", 0m);
        AddAssignment(db, organizationId, memberIds[0], group, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var run = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);

        var claim = Assert.Single(run.Claims);
        Assert.Equal(0m, claim.Amount);
        Assert.Null(claim.SkipReason);
        Assert.Contains("0,00", claim.Hint);
        Assert.False(claim.IncludedInRun);
        Assert.Equal(1, run.HintClaimCount);
        Assert.Equal(0, run.SkippedClaimCount);
        Assert.Equal(0, run.IncludedClaimCount);
        Assert.Empty(run.Transactions);
    }

    /// <summary>Erfordert für den Export ein Einzugsdatum und eine Bestätigung, aber keine Vorabinformation.</summary>
    [Fact]
    public async Task ExportEnforcesPlannedDateAndConfirmationWithoutPreNotification()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 2);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 120m);
        AddAssignment(db, organizationId, memberIds[0], group, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[1], group, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        AddReadyPayer(db, organizationId, memberIds[1], 1);
        await db.SaveChangesAsync();
        var sender = new FakeNotificationSender();
        var service = new ContributionRunService(db, sender);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var run = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", null, 14), default);
        Assert.Contains("Geplantes Einzugsdatum fehlt.", run.ExportBlockers);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExportAsync(
            organizationId, actorId, run.ContributionRunId, new(true, false), default));

        await service.UpdateAsync(organizationId, actorId, run.ContributionRunId,
            new(null, null, today.AddDays(2), 14), default);
        var ready = (await service.GetAsync(organizationId, run.ContributionRunId, default))!;
        Assert.Empty(ready.PreNotifications);
        Assert.DoesNotContain(ready.ExportBlockers, item => item.Contains("Vorabinformation") || item.Contains("Kalendertage"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ExportAsync(
            organizationId, actorId, run.ContributionRunId, new(false, false), default));
        var exported = (await service.ExportAsync(organizationId, actorId, run.ContributionRunId,
            new(true, false), default))!;
        Assert.Equal("Exported", exported.Status);
        Assert.Empty(exported.PreNotifications);
        Assert.Equal(2, exported.PaymentFile!.TransactionCount);
    }

    /// <summary>Versendet die optionale Vorabinformation an alle Mitglieder mit E-Mail-Adresse, auch wenn Beiträge übersprungen werden.</summary>
    [Fact]
    public async Task OptionalPreNotificationGoesToAllMembersWithEmailAddress()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 3);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 120m);
        AddAssignment(db, organizationId, memberIds[0], group, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[1], group, year, runGroup.GroupId);
        AddAssignment(db, organizationId, memberIds[2], group, year, runGroup.GroupId);
        db.Members.Single(item => item.MemberId == memberIds[2]).PrimaryEmail = null;
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        await db.SaveChangesAsync();
        var sender = new FakeNotificationSender();
        var service = new ContributionRunService(db, sender);
        var created = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), 14), default);

        var notified = (await service.SendPreNotificationsAsync(
            organizationId, actorId, created.ContributionRunId, default))!;

        Assert.Equal(2, notified.PreNotifications.Count);
        Assert.Equal(["mitglied0@example.invalid", "mitglied1@example.invalid"],
            sender.Recipients.OrderBy(item => item).ToArray());
        Assert.All(notified.PreNotifications, item => Assert.Equal("Sent", item.Status));
        Assert.DoesNotContain(notified.PreNotifications, item => item.RecipientEmail == null);
    }

    /// <summary>Lässt den Export trotz fehlgeschlagener Vorabinformation ohne Zusatzbestätigung zu.</summary>
    [Fact]
    public async Task FailedPreNotificationDoesNotBlockExport()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 1);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 120m);
        AddAssignment(db, organizationId, memberIds[0], group, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        await db.SaveChangesAsync();
        var sender = new FakeNotificationSender { Fail = true };
        var service = new ContributionRunService(db, sender);
        var created = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), 14), default);
        var notified = (await service.SendPreNotificationsAsync(
            organizationId, actorId, created.ContributionRunId, default))!;
        Assert.All(notified.PreNotifications, item =>
        {
            Assert.Equal("Failed", item.Status);
            Assert.Contains("SMTP", item.ErrorReason);
        });
        Assert.DoesNotContain(notified.ExportBlockers, item => item.Contains("Vorabinformation") || item.Contains("fehlgeschlagen"));
        var exported = (await service.ExportAsync(organizationId, actorId, created.ContributionRunId,
            new(true, false), default))!;
        Assert.Equal("Exported", exported.Status);
    }

    /// <summary>Löscht nur vorbereitete Beitragsläufe und erhält exportierte Läufe sowie Jahresforderungen.</summary>
    [Fact]
    public async Task DraftRunCanBeDeletedButExportedRunCannot()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 1);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 120m);
        AddAssignment(db, organizationId, memberIds[0], group, year, runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var draft = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);
        await service.SendPreNotificationsAsync(organizationId, actorId, draft.ContributionRunId, default);
        Assert.True(await service.DeleteAsync(organizationId, actorId, draft.ContributionRunId, default));
        Assert.Null(await service.GetAsync(organizationId, draft.ContributionRunId, default));
        Assert.Empty(await db.ContributionRunPreNotifications.ToListAsync());
        Assert.Empty(await db.ContributionClaims.ToListAsync());

        var exportedRun = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);
        var claim = Assert.Single(await db.ContributionClaims.ToListAsync());
        Assert.Equal(claim.ContributionClaimId, Assert.Single(exportedRun.Claims).ContributionClaimId);
        await service.ExportAsync(organizationId, actorId, exportedRun.ContributionRunId, new(true, false), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.DeleteAsync(organizationId, actorId, exportedRun.ContributionRunId, default));
        Assert.NotNull(await service.GetAsync(organizationId, exportedRun.ContributionRunId, default));
        Assert.Contains(await db.AuditEntries.ToListAsync(), item =>
            item.Action == "ContributionRunDeleted" && item.EntityId == draft.ContributionRunId);
    }

    /// <summary>Liest die Standard-Vorabfrist aus den Organisationseinstellungen.</summary>
    [Fact]
    public async Task DefaultLeadDaysAreReadFromOrganizationSettings()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 1);
        var organization = await db.Organizations.SingleAsync();
        organization.Settings = """{"sepaCreditorIdentifier":"DE98ZZZ09999999999","sepaCreditorIban":"DE89370400440532013000","sepaPreNotificationLeadDays":21}""";
        var runGroup = AddRunGroup(db, organizationId, "Fußball");
        var group = AddGroup(db, organizationId, "Erwachsene", 120m);
        AddAssignment(db, organizationId, memberIds[0], group, TestYear(), runGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        await db.SaveChangesAsync();
        var run = await new ContributionRunService(db, new FakeNotificationSender())
            .CreateAsync(organizationId, actorId,
                new(runGroup.GroupId, TestYear(), "PerPayer", CollectionDate(), null), default);
        Assert.Equal(21, run.PreNotificationLeadDays);
    }

    /// <summary>Befreit Forderungen durch Ehrungen, aktualisiert offene Forderungen und schließt sie von Lastschrift und Vorabinformation aus.</summary>
    [Fact]
    public async Task FeeExemptionHonorsZeroClaimsExcludeThemAndUpdateOpenClaims()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 3);
        var year = TestYear();
        var mainGroup = AddRunGroup(db, organizationId, "Hauptverein", isMainGroup: true);
        var mainFee = AddGroup(db, organizationId, "Hauptbeitrag", 100m, scope: "Main");
        foreach (var memberId in memberIds)
            AddAssignment(db, organizationId, memberId, mainFee, year, mainGroup.GroupId);
        AddReadyPayer(db, organizationId, memberIds[2], 2);
        var mainHonor = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehrenmitglied", FeeExemptionScope = "Main"
        };
        var allHonor = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehrenbürger", FeeExemptionScope = "All"
        };
        db.Honors.AddRange(mainHonor, allHonor);
        db.MemberHonors.AddRange(
            new MemberHonor
            {
                MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberIds[0],
                HonorId = mainHonor.HonorId, AwardedAt = new DateOnly(2020, 1, 1)
            },
            new MemberHonor
            {
                MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberIds[1],
                HonorId = allHonor.HonorId
            });
        var memberWithoutBank = await db.Members.SingleAsync(item => item.MemberId == memberIds[0]);
        memberWithoutBank.HasNoBankAccount = true;
        await db.SaveChangesAsync();
        var sender = new FakeNotificationSender();
        var service = new ContributionRunService(db, sender);

        var run = await service.CreateAsync(organizationId, actorId,
            new(mainGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);

        Assert.Equal(3, run.Claims.Count);
        Assert.Equal(100m, run.TotalAmount);
        Assert.Equal(2, run.HintClaimCount);
        Assert.Equal(0, run.SkippedClaimCount);
        var exemptMain = run.Claims.Single(item => item.MemberId == memberIds[0]);
        Assert.Equal(0m, exemptMain.Amount);
        Assert.False(exemptMain.IncludedInRun);
        Assert.Null(exemptMain.SkipReason);
        Assert.Equal("Beitragsfrei durch Ehrung: Ehrenmitglied", exemptMain.Hint);
        var exemptAll = run.Claims.Single(item => item.MemberId == memberIds[1]);
        Assert.Equal(0m, exemptAll.Amount);
        Assert.Equal("Beitragsfrei durch Ehrung: Ehrenbürger", exemptAll.Hint);
        var regular = run.Claims.Single(item => item.MemberId == memberIds[2]);
        Assert.Equal(100m, regular.Amount);
        Assert.True(regular.IncludedInRun);
        Assert.Null(regular.Hint);
        var transaction = Assert.Single(run.Transactions);
        Assert.Equal(memberIds[2], transaction.PayerMemberId);
        var storedExempt = await db.ContributionClaims.AsNoTracking().SingleAsync(item => item.MemberId == memberIds[0]);
        Assert.Equal(mainHonor.HonorId, storedExempt.FeeExemptionHonorId);
        Assert.Equal(0m, storedExempt.Amount);

        await service.SendPreNotificationsAsync(organizationId, actorId, run.ContributionRunId, default);
        Assert.Equal(["mitglied2@example.invalid"], sender.Recipients);

        db.MemberHonors.Add(new MemberHonor
        {
            MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberIds[2],
            HonorId = mainHonor.HonorId
        });
        await db.SaveChangesAsync();
        var fullyExempt = await service.UpdateAsync(organizationId, actorId, run.ContributionRunId,
            new(mainGroup.GroupId, null, null, null), default);
        Assert.Equal(0m, fullyExempt!.TotalAmount);
        Assert.Empty(fullyExempt.Transactions);
        Assert.Equal(3, fullyExempt.HintClaimCount);
        var claimAfterExemption = await db.ContributionClaims.SingleAsync(item => item.MemberId == memberIds[2]);
        Assert.Equal(0m, claimAfterExemption.Amount);
        Assert.Equal(mainHonor.HonorId, claimAfterExemption.FeeExemptionHonorId);

        db.MemberHonors.Remove(await db.MemberHonors.SingleAsync(item => item.MemberId == memberIds[2]));
        await db.SaveChangesAsync();
        var restored = await service.UpdateAsync(organizationId, actorId, run.ContributionRunId,
            new(mainGroup.GroupId, null, null, null), default);
        Assert.Equal(100m, restored!.TotalAmount);
        Assert.Single(restored.Transactions);
        var claimRestored = await db.ContributionClaims.SingleAsync(item => item.MemberId == memberIds[2]);
        Assert.Equal(100m, claimRestored.Amount);
        Assert.Null(claimRestored.FeeExemptionHonorId);

        await service.ExportAsync(organizationId, actorId, run.ContributionRunId, new(true, false), default);
        Assert.Equal("Included", (await db.ContributionClaims.AsNoTracking()
            .SingleAsync(item => item.MemberId == memberIds[2])).Status);
        Assert.Equal("Open", (await db.ContributionClaims.AsNoTracking()
            .SingleAsync(item => item.MemberId == memberIds[0])).Status);
    }

    /// <summary>Prüft, dass der Beitragslauf den aktuellen Jahresbetrag der Beitragsgruppe verwendet und Änderungen am Beitrag sich beim nächsten Lauf auswirken.</summary>
    [Fact]
    public async Task RunUsesCurrentContributionGroupAmountAfterChange()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDatabase(connection);
        await db.Database.MigrateAsync();
        var (organizationId, actorId, memberIds) = await SeedAsync(db, 1);
        var year = TestYear();
        var runGroup = AddRunGroup(db, organizationId, "Hauptverein", isMainGroup: true);
        var fee = AddGroup(db, organizationId, "Hauptbeitrag", 100m, scope: "Main");
        var assignment = new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
            MemberId = memberIds[0], ContributionGroupId = fee.ContributionGroupId, GroupId = runGroup.GroupId,
            ValidFrom = new DateOnly(year - 2, 1, 1), AnnualAmountAtAssignment = 100m,
            EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR"
        };
        db.ContributionGroupAssignments.Add(assignment);
        AddReadyPayer(db, organizationId, memberIds[0], 0);
        await db.SaveChangesAsync();
        var service = new ContributionRunService(db, new FakeNotificationSender());

        var firstRun = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);
        Assert.Equal(100m, Assert.Single(firstRun.Claims).Amount);

        // Beitragsdefinition ändern; die Zuordnung behält ihren alten Schnappschuss.
        fee.AnnualAmount = 150m;
        await db.SaveChangesAsync();
        var secondRun = await service.CreateAsync(organizationId, actorId,
            new(runGroup.GroupId, year, "PerPayer", CollectionDate(), null), default);
        Assert.Equal(150m, Assert.Single(secondRun.Claims).Amount);
        var storedClaim = await db.ContributionClaims.AsNoTracking()
            .SingleAsync(item => item.MemberId == memberIds[0] && item.ContributionYear == year);
        Assert.Equal(150m, storedClaim.Amount);
        Assert.Equal(100m, (await db.ContributionGroupAssignments.AsNoTracking()
            .SingleAsync(item => item.ContributionGroupAssignmentId == assignment.ContributionGroupAssignmentId))
            .AnnualAmountAtAssignment);
    }

    /// <summary>Erzeugt eine isolierte SQLite-Datenbank für Beitragslauftests.</summary>
    private static WeVereinDbContext CreateDatabase(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);

    /// <summary>Wählt ein Beitragsjahr und ein in der Zukunft liegendes Einzugsdatum für Tests.</summary>
    private static int TestYear() => DateOnly.FromDateTime(DateTime.UtcNow).Year + 1;

    /// <summary>Liefert ein geplantes Einzugsdatum oberhalb der Standard-Vorabfrist.</summary>
    private static DateOnly CollectionDate() => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);

    /// <summary>Legt Verein, Administrator und Mitglieder mit E-Mail-Adressen an.</summary>
    private static async Task<(Guid OrganizationId, Guid ActorId, Guid[] Members)> SeedAsync(
        WeVereinDbContext db, int memberCount = 3)
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var memberIds = Enumerable.Range(0, memberCount).Select(_ => Guid.NewGuid()).ToArray();
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId,
            Name = "Testverein",
            TimeZone = "UTC",
            Settings = """{"sepaCreditorIdentifier":"DE98ZZZ09999999999","sepaCreditorIban":"DE89370400440532013000","sepaCreditorName":"Testverein"}"""
        });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin", Email = "admin@example.invalid"
        });
        for (var index = 0; index < memberCount; index++)
        {
            db.Members.Add(new Member
            {
                OrganizationId = organizationId,
                MemberId = memberIds[index],
                MemberType = "Person",
                FirstName = $"Mitglied{index}",
                LastName = "Test",
                PrimaryEmail = $"mitglied{index}@example.invalid",
                Status = "Active"
            });
        }
        await db.SaveChangesAsync();
        return (organizationId, actorId, memberIds);
    }

    /// <summary>Legt eine Gruppe oder Abteilung als Auswahlziel für Beitragsläufe an.</summary>
    private static Group AddRunGroup(WeVereinDbContext db, Guid organizationId, string name, bool isMainGroup = false)
    {
        var group = new Group
        {
            GroupId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = name,
            IsMainGroup = isMainGroup,
            IsActive = true
        };
        db.Groups.Add(group);
        return group;
    }

    /// <summary>Legt eine Beitragsgruppe mit optionalen Altersstufen an.</summary>
    private static ContributionGroup AddGroup(
        WeVereinDbContext db, Guid organizationId, string name, decimal? annualAmount,
        ContributionAgeTier[]? tiers = null, string scope = "Main")
    {
        var group = new ContributionGroup
        {
            ContributionGroupId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = name,
            AnnualAmount = annualAmount,
            Currency = "EUR",
            EntryRule = "FullYear",
            IsActive = true,
            Scope = scope
        };
        if (tiers is not null)
        {
            foreach (var tier in tiers)
            {
                tier.ContributionAgeTierId = Guid.NewGuid();
                tier.OrganizationId = organizationId;
                tier.ContributionGroupId = group.ContributionGroupId;
                group.AgeTiers.Add(tier);
            }
        }
        db.ContributionGroups.Add(group);
        return group;
    }

    /// <summary>Ordnet eine Beitragsgruppe dem Mitglied ab Jahresbeginn für eine Gruppe oder den Hauptverein zu.</summary>
    private static void AddAssignment(
        WeVereinDbContext db, Guid organizationId, Guid memberId, ContributionGroup group, int year,
        Guid? runGroupId = null) =>
        db.ContributionGroupAssignments.Add(new ContributionGroupAssignment
        {
            ContributionGroupAssignmentId = Guid.NewGuid(),
            OrganizationId = organizationId,
            MemberId = memberId,
            ContributionGroupId = group.ContributionGroupId,
            GroupId = runGroupId,
            ValidFrom = new DateOnly(year, 1, 1),
            AnnualAmountAtAssignment = group.AnnualAmount,
            EntryRuleAtAssignment = group.EntryRule,
            CurrencyAtAssignment = group.Currency
        });

    /// <summary>Legt eine gültige Bankverbindung und ein aktives Mandat für ein zahlendes Mitglied an.</summary>
    private static void AddReadyPayer(WeVereinDbContext db, Guid organizationId, Guid memberId, int index)
    {
        var account = new MemberBankAccount
        {
            MemberBankAccountId = Guid.NewGuid(),
            OrganizationId = organizationId,
            PayerMemberId = memberId,
            AccountHolder = $"Mitglied{index} Test",
            Iban = "DE89370400440532013000"
        };
        db.MemberBankAccounts.Add(account);
        db.DirectDebitMandates.Add(new DirectDebitMandate
        {
            DirectDebitMandateId = Guid.NewGuid(),
            OrganizationId = organizationId,
            PayerMemberId = memberId,
            MemberBankAccountId = account.MemberBankAccountId,
            MandateReference = $"MANDATE-{index}",
            GrantedAt = new DateOnly(2020, 1, 1),
            Status = "Active"
        });
    }

    /// <summary>Simuliert den Versand der Vorabinformation mit optionalem Fehler.</summary>
    private sealed class FakeNotificationSender : IContributionPreNotificationSender
    {
        public bool Fail { get; set; }
        public List<string> Recipients { get; } = [];

        /// <summary>Protokolliert Empfänger und Erfolg oder wirft bei aktiviertem Fehler eine SMTP-Meldung.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken)
        {
            if (Fail) throw new InvalidOperationException("SMTP nicht erreichbar");
            Recipients.Add(recipientEmail);
            return Task.CompletedTask;
        }
    }
}
