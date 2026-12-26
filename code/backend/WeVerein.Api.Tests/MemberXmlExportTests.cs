using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Inhalt, Berechtigungen, Fehlerbehandlung und Protokollierung des vollständigen XML-Exports.</summary>
public sealed class MemberXmlExportTests
{
    /// <summary>Exportiert Stammdaten, Historien, Beiträge, Kontakte, Zahler und Finanzdaten ohne Geheimnisse oder Protokolldaten.</summary>
    [Fact]
    public async Task XmlExportIncludesFullDataPayersAndAuditWithoutSecrets()
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tempDirectory = CreateTempDirectory();
        try
        {
            var dependent = Member(organizationId, "Mia", "Müller & Söhne <Test>");
            dependent.MemberNumber = 7;
            dependent.BirthDate = new DateOnly(1990, 5, 6);
            dependent.Address = new MemberAddress { Street = "Hauptstraße 1", City = "Köln", PostalCode = "50667" };
            dependent.PrimaryEmail = "mia@example.invalid";
            dependent.Phone = "+49 1";
            dependent.Mobile = "+49 2";
            dependent.EntryDate = new DateOnly(2020, 1, 1);
            dependent.ExitDate = new DateOnly(2025, 12, 31);
            var dependentHonor = new Honor
            {
                HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehre & Preis"
            };
            var dependentMemberHonor = new MemberHonor
            {
                MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId,
                MemberId = dependent.MemberId, HonorId = dependentHonor.HonorId
            };
            dependent.HasNoBankAccount = true;
            var internalPayer = Member(organizationId, "Peter", "Zahler");
            internalPayer.MemberNumber = 2;
            var externalDependent = Member(organizationId, "Eva", "Extern");
            externalDependent.MemberNumber = 8;
            var foreign = Member(Guid.NewGuid(), "Fremd", "Mitglied");
            var customField = new CustomFieldDefinition
            {
                CustomFieldId = Guid.NewGuid(), OrganizationId = organizationId, EntityType = "Member",
                Label = "Alte Mitgliedsnummer", FieldType = "Text", SortOrder = 1
            };
            dependent.CustomFieldValues = JsonSerializer.Serialize(
                new Dictionary<Guid, string?> { [customField.CustomFieldId] = "ALT-77" });
            var group = new Group { GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Fußball" };
            var timedGroup = new Group { GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Jugend" };
            dependent.GroupIds = JsonSerializer.Serialize(new[] { group.GroupId });
            var oldMembership = new Membership
            {
                MembershipId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = dependent.MemberId,
                StartDate = new DateOnly(2018, 1, 1), EndDate = new DateOnly(2019, 12, 31), Status = "Ended",
                GroupIds = JsonSerializer.Serialize(new[] { group.GroupId })
            };
            var currentMembership = new Membership
            {
                MembershipId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = dependent.MemberId,
                StartDate = new DateOnly(2020, 1, 1), Status = "Active", GroupIds = "[]"
            };
            var contributionGroupId = Guid.NewGuid();
            var contributionGroup = new ContributionGroup
            {
                ContributionGroupId = contributionGroupId, OrganizationId = organizationId, Name = "Erwachsene",
                AnnualAmount = 120.50m, Currency = "EUR", EntryRule = "FullYear", IsActive = true,
                CreatedFromDfbNet = true, SourceAmount = 10m, SourceInterval = "monatlich",
                AgeTiers =
                [
                    new ContributionAgeTier { ContributionAgeTierId = Guid.NewGuid(), OrganizationId = organizationId,
                        ContributionGroupId = contributionGroupId, AgeFrom = 0, AgeTo = 17, AnnualAmount = 60m },
                    new ContributionAgeTier { ContributionAgeTierId = Guid.NewGuid(), OrganizationId = organizationId,
                        ContributionGroupId = contributionGroupId, AgeFrom = 18, AgeTo = null, AnnualAmount = 120.50m }
                ]
            };
            var contributionAssignment = new ContributionGroupAssignment
            {
                ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                MemberId = dependent.MemberId, ContributionGroupId = contributionGroup.ContributionGroupId,
                ValidFrom = new DateOnly(2024, 1, 1), AnnualAmountAtAssignment = 120.50m,
                EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR", IsChange = false
            };
            var payerGroup = new ContributionGroup
            {
                ContributionGroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Familie",
                AnnualAmount = 60m, Currency = "EUR", EntryRule = "FullYear", IsActive = true
            };
            var payerContributionAssignment = new ContributionGroupAssignment
            {
                ContributionGroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                MemberId = internalPayer.MemberId, ContributionGroupId = payerGroup.ContributionGroupId,
                ValidFrom = new DateOnly(2020, 1, 1), AnnualAmountAtAssignment = 60m,
                EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR", IsChange = true
            };
            var externalPayer = new ExternalPayer
            {
                ExternalPayerId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Oma & Opa",
                Email = "grosseltern@example.invalid", Phone = "123", Address = "Externweg 1"
            };
            var contact = new Contact
            {
                ContactId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = dependent.MemberId,
                ContactType = "Emergency", FirstName = "Kontakt", LastName = "Person",
                Email = "kontakt@example.invalid", Phone = "456", Address = "Kontaktweg 2", Notes = "Notiz"
            };
            var payerContact = new Contact
            {
                ContactId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = internalPayer.MemberId,
                ContactType = "Other", LastName = "Zahlerkontakt", Email = "zahler@example.invalid"
            };
            var bankAccount = new MemberBankAccount
            {
                MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId,
                PayerMemberId = internalPayer.MemberId, AccountHolder = "Peter Zahler",
                Iban = "DE02120300000000202051", Bic = "BYLADEM1001", BankName = "Bank"
            };
            var mandate = new DirectDebitMandate
            {
                DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId,
                PayerMemberId = internalPayer.MemberId, MemberBankAccountId = bankAccount.MemberBankAccountId,
                MandateReference = "MANDAT-1", GrantedAt = new DateOnly(2021, 2, 3),
                ValidFrom = new DateOnly(2021, 3, 1), Status = "Active", AuthorizationEvidence = "Unterschrift",
                SourceIndicator = "wiederkehrend", RequiresReview = false
            };
            var externalBankAccount = new MemberBankAccount
            {
                MemberBankAccountId = Guid.NewGuid(), OrganizationId = organizationId,
                ExternalPayerId = externalPayer.ExternalPayerId, AccountHolder = "Oma",
                Iban = "DE02120300000000202052"
            };
            var externalMandate = new DirectDebitMandate
            {
                DirectDebitMandateId = Guid.NewGuid(), OrganizationId = organizationId,
                ExternalPayerId = externalPayer.ExternalPayerId,
                MemberBankAccountId = externalBankAccount.MemberBankAccountId,
                MandateReference = "MANDAT-2", Status = "Active", RequiresReview = true
            };
            var memberAccount = new MemberAccount
            {
                MemberAccountId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = dependent.MemberId,
                Email = "mia@example.invalid", NormalizedEmail = "MIA@EXAMPLE.INVALID",
                PasswordHash = "secret-password-hash", InvitationHash = "secret-invitation-hash",
                SecurityStamp = Guid.NewGuid()
            };
            var groupAssignment = new GroupAssignment
            {
                GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId,
                GroupId = timedGroup.GroupId, MemberId = dependent.MemberId,
                ValidFrom = new DateOnly(2024, 1, 1), ValidUntil = new DateOnly(2024, 12, 31)
            };
            await using var db = await CreateDatabaseAsync(organizationId, actorId,
                "members.read", "contacts.read", "finance.read", "administration.read");
            db.Members.AddRange(dependent, internalPayer, externalDependent, foreign);
            db.Honors.Add(dependentHonor);
            db.MemberHonors.Add(dependentMemberHonor);
            db.CustomFieldDefinitions.Add(customField);
            db.Groups.AddRange(group, timedGroup);
            db.Memberships.AddRange(oldMembership, currentMembership);
            db.ContributionGroups.AddRange(contributionGroup, payerGroup);
            db.ContributionGroupAssignments.AddRange(contributionAssignment, payerContributionAssignment);
            db.ExternalPayers.Add(externalPayer);
            db.ContributionPayerAssignments.AddRange(
                new ContributionPayerAssignment
                {
                    OrganizationId = organizationId, MemberId = dependent.MemberId,
                    PayerMemberId = internalPayer.MemberId
                },
                new ContributionPayerAssignment
                {
                    OrganizationId = organizationId, MemberId = externalDependent.MemberId,
                    ExternalPayerId = externalPayer.ExternalPayerId
                });
            db.Contacts.AddRange(contact, payerContact);
            db.MemberBankAccounts.AddRange(bankAccount, externalBankAccount);
            db.DirectDebitMandates.AddRange(mandate, externalMandate);
            db.MemberAccounts.Add(memberAccount);
            db.GroupAssignments.Add(groupAssignment);
            await db.SaveChangesAsync();

            var controller = CreateController(db, organizationId, actorId, tempDirectory);
            var request = new MemberXmlExportRequest(
                new MemberListQuery { VisibleColumns = ["firstName", "lastName"] },
                [dependent.MemberId, externalDependent.MemberId, foreign.MemberId], true);
            var response = await controller.ExportXml(request, default);
            var result = Assert.IsType<FileStreamResult>(response);
            Assert.Equal("application/xml; charset=utf-8", result.ContentType);
            Assert.Equal("mitglieder.xml", result.FileDownloadName);
            Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
            string xml;
            await using (var stream = result.FileStream)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8);
                xml = await reader.ReadToEndAsync();
            }
            Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", xml);
            Assert.Contains("Müller &amp; Söhne &lt;Test&gt;", xml);
            Assert.DoesNotContain("secret-password-hash", xml);
            Assert.DoesNotContain("secret-invitation-hash", xml);
            Assert.DoesNotContain("MemberAccount", xml);
            Assert.DoesNotContain("MemberXmlExported", xml);
            Assert.DoesNotContain("Fremd", xml);

            var document = XDocument.Parse(xml);
            var root = Assert.IsType<XElement>(document.Root);
            Assert.Equal("MembersExport", root.Name.LocalName);
            Assert.Equal("1", root.Attribute("formatVersion")?.Value);
            Assert.NotNull(root.Attribute("generatedAt"));
            var members = root.Element("Members")!.Elements("Member").ToList();
            Assert.Equal(3, members.Count);
            Assert.Equal(2, members.Count(member => member.Attribute("selected")?.Value == "true"));

            var dependentNode = members.Single(member =>
                member.Attribute("memberId")?.Value == dependent.MemberId.ToString());
            Assert.Equal("true", dependentNode.Attribute("selected")?.Value);
            Assert.Equal("7", dependentNode.Element("MemberNumber")?.Value);
            Assert.Equal("Mia", dependentNode.Element("FirstName")?.Value);
            Assert.Equal("Müller & Söhne <Test>", dependentNode.Element("LastName")?.Value);
            Assert.Equal("1990-05-06", dependentNode.Element("BirthDate")?.Value);
            Assert.Equal("Hauptstraße 1", dependentNode.Element("Address")?.Element("Street")?.Value);
            Assert.Equal("Köln", dependentNode.Element("Address")?.Element("City")?.Value);
            Assert.Equal("50667", dependentNode.Element("Address")?.Element("PostalCode")?.Value);
            Assert.Equal("mia@example.invalid", dependentNode.Element("PrimaryEmail")?.Value);
            Assert.Equal("+49 1", dependentNode.Element("Phone")?.Value);
            Assert.Equal("+49 2", dependentNode.Element("Mobile")?.Value);
            Assert.Equal("2020-01-01", dependentNode.Element("EntryDate")?.Value);
            Assert.Equal("2025-12-31", dependentNode.Element("ExitDate")?.Value);
            Assert.Equal("Active", dependentNode.Element("Status")?.Value);
            Assert.Equal("Ehre & Preis", dependentNode.Element("Honors")?.Element("Honor")?.Value);
            Assert.Equal("true", dependentNode.Element("HasNoBankAccount")?.Value);
            var customFieldNode = Assert.Single(dependentNode.Element("CustomFields")!.Elements("CustomField"));
            Assert.Equal(customField.CustomFieldId.ToString(), customFieldNode.Attribute("customFieldId")?.Value);
            Assert.Equal("Alte Mitgliedsnummer", customFieldNode.Element("Label")?.Value);
            Assert.Equal("ALT-77", customFieldNode.Element("Value")?.Value);
            var memberships = dependentNode.Element("Memberships")!.Elements("Membership").ToList();
            Assert.Equal(2, memberships.Count);
            Assert.Equal("2018-01-01", memberships[0].Element("StartDate")?.Value);
            Assert.Equal("2019-12-31", memberships[0].Element("EndDate")?.Value);
            Assert.Equal(group.GroupId.ToString(), memberships[0].Element("GroupIds")?.Element("GroupId")?.Value);
            var assignmentNode = Assert.Single(
                dependentNode.Element("ContributionGroupAssignments")!.Elements("ContributionGroupAssignment"));
            Assert.Equal("120.50", assignmentNode.Element("AnnualAmountAtAssignment")?.Value);
            var contributionGroupNode = Assert.IsType<XElement>(assignmentNode.Element("ContributionGroup"));
            Assert.Equal("Erwachsene", contributionGroupNode.Element("Name")?.Value);
            Assert.Equal("120.50", contributionGroupNode.Element("AnnualAmount")?.Value);
            Assert.Equal("true", contributionGroupNode.Element("CreatedFromDfbNet")?.Value);
            var ageTiers = contributionGroupNode.Element("AgeTiers")!.Elements("AgeTier").ToList();
            Assert.Equal(2, ageTiers.Count);
            Assert.Equal("0", ageTiers[0].Attribute("ageFrom")?.Value);
            Assert.Equal("17", ageTiers[0].Attribute("ageTo")?.Value);
            Assert.Equal("60", ageTiers[0].Element("AnnualAmount")?.Value);
            Assert.Null(ageTiers[1].Attribute("ageTo"));
            var dependentPayer = Assert.IsType<XElement>(dependentNode.Element("PayerAssignment"));
            Assert.Equal("Member", dependentPayer.Attribute("type")?.Value);
            Assert.Equal(internalPayer.MemberId.ToString(), dependentPayer.Attribute("payerMemberId")?.Value);
            var dependentContact = Assert.Single(dependentNode.Element("Contacts")!.Elements("Contact"));
            Assert.Equal("Notiz", dependentContact.Element("Notes")?.Value);
            var dependentGroups = dependentNode.Element("Groups")!.Elements("Group").ToList();
            Assert.Equal(2, dependentGroups.Count);
            Assert.Contains(dependentGroups, node => node.Element("Name")?.Value == "Fußball");
            var timedNode = dependentGroups.Single(node => node.Element("Name")?.Value == "Jugend");
            Assert.Equal("2024-01-01", timedNode.Element("ValidFrom")?.Value);
            Assert.Equal("2024-12-31", timedNode.Element("ValidUntil")?.Value);

            var payerNode = members.Single(member =>
                member.Attribute("memberId")?.Value == internalPayer.MemberId.ToString());
            Assert.Equal("false", payerNode.Attribute("selected")?.Value);
            Assert.Equal("true", payerNode.Element("PaysForOthers")?.Value);
            var payerAssignmentNode = Assert.Single(
                payerNode.Element("ContributionGroupAssignments")!.Elements("ContributionGroupAssignment"));
            Assert.Equal("true", payerAssignmentNode.Element("IsChange")?.Value);
            Assert.Equal("Familie", payerAssignmentNode.Element("ContributionGroup")?.Element("Name")?.Value);
            Assert.Equal("Zahlerkontakt", payerNode.Element("Contacts")?.Element("Contact")?.Element("LastName")?.Value);
            var accountNode = Assert.Single(payerNode.Element("BankAccounts")!.Elements("BankAccount"));
            Assert.Equal("DE02120300000000202051", accountNode.Element("Iban")?.Value);
            Assert.Null(accountNode.Element("PaymentMethod"));
            var mandateNode = Assert.Single(payerNode.Element("DirectDebitMandates")!.Elements("DirectDebitMandate"));
            Assert.Equal("MANDAT-1", mandateNode.Element("MandateReference")?.Value);
            Assert.Equal(bankAccount.MemberBankAccountId.ToString(), mandateNode.Element("BankAccountId")?.Value);

            var externalDependentNode = members.Single(member =>
                member.Attribute("memberId")?.Value == externalDependent.MemberId.ToString());
            var externalAssignmentNode = Assert.IsType<XElement>(externalDependentNode.Element("PayerAssignment"));
            Assert.Equal("External", externalAssignmentNode.Attribute("type")?.Value);
            Assert.Equal(externalPayer.ExternalPayerId.ToString(),
                externalAssignmentNode.Attribute("externalPayerId")?.Value);
            var externalNode = Assert.Single(root.Element("ExternalPayers")!.Elements("ExternalPayer"));
            Assert.Equal("Oma & Opa", externalNode.Element("Name")?.Value);
            Assert.Equal("DE02120300000000202052",
                externalNode.Element("BankAccounts")?.Element("BankAccount")?.Element("Iban")?.Value);
            Assert.Equal("MANDAT-2",
                externalNode.Element("DirectDebitMandates")?.Element("DirectDebitMandate")
                    ?.Element("MandateReference")?.Value);
            Assert.Equal("true",
                externalNode.Element("DirectDebitMandates")?.Element("DirectDebitMandate")
                    ?.Element("RequiresReview")?.Value);

            var audit = Assert.Single(db.AuditEntries.ToList());
            Assert.Equal("MemberXmlExported", audit.Action);
            Assert.Equal("MemberExport", audit.EntityType);
            Assert.Equal(actorId, audit.AdministratorId);
            Assert.Equal("XML-Export für 2 ausgewählte Mitglieder erstellt.", audit.ChangeSummary);
            Assert.DoesNotContain("Mia", audit.ChangeSummary);
            Assert.DoesNotContain("Müller", audit.ChangeSummary);
            Assert.DoesNotContain("DE02120300000000202051", audit.ChangeSummary);
            Assert.DoesNotContain("MANDAT-1", audit.ChangeSummary);
            Assert.Empty(Directory.GetFiles(tempDirectory));
        }
        finally
        {
            if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true);
        }
    }

    /// <summary>Exportiert bei Alle-Auswahl nur die aktive Treffermenge ohne ausgeschlossene oder fremde Mitglieder.</summary>
    [Fact]
    public async Task ExportSelectAllUsesCurrentFilterAndExclusions()
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tempDirectory = CreateTempDirectory();
        try
        {
            var included = Member(organizationId, "Anna", "Auswahl");
            var excluded = Member(organizationId, "Berta", "Auswahl");
            var filtered = Member(organizationId, "Cara", "Andere");
            var foreign = Member(Guid.NewGuid(), "Fremd", "Auswahl");
            await using var db = await CreateDatabaseAsync(organizationId, actorId,
                "members.read", "contacts.read", "finance.read", "administration.read");
            db.Members.AddRange(included, excluded, filtered, foreign);
            await db.SaveChangesAsync();
            var controller = CreateController(db, organizationId, actorId, tempDirectory);
            var filter = new MemberListQuery { Search = "Auswahl", VisibleColumns = ["lastName"] };
            var xmlResponse = await controller.ExportXml(
                new MemberXmlExportRequest(filter, [], true, true, [excluded.MemberId]), default);
            var xmlResult = Assert.IsType<FileStreamResult>(xmlResponse);
            await using (var stream = xmlResult.FileStream)
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var xml = await reader.ReadToEndAsync();
                Assert.Contains(included.MemberId.ToString(), xml);
                Assert.DoesNotContain(excluded.MemberId.ToString(), xml);
                Assert.DoesNotContain("Cara", xml);
                Assert.DoesNotContain("Fremd", xml);
            }
            var csvResponse = await controller.Export(
                new MemberExportRequest(filter, [], ["firstName"], true, [included.MemberId]), default);
            var csvResult = Assert.IsType<FileStreamResult>(csvResponse);
            await using (var stream = csvResult.FileStream)
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var csv = await reader.ReadToEndAsync();
                Assert.Contains("Berta", csv);
                Assert.DoesNotContain("Anna", csv);
                Assert.DoesNotContain("Cara", csv);
                Assert.DoesNotContain("Fremd", csv);
            }
            Assert.Empty(Directory.GetFiles(tempDirectory));
        }
        finally
        {
            if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true);
        }
    }

    /// <summary>Blockiert den XML-Export bei fehlenden Leserechten mit einer klaren Meldung.</summary>
    [Fact]
    public async Task XmlExportBlocksMissingReadPermissionsWithClearMessage()
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tempDirectory = CreateTempDirectory();
        try
        {
            var member = Member(organizationId, "Ada", "Lovelace");
            await using var db = await CreateDatabaseAsync(organizationId, actorId, "members.read");
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var controller = CreateController(db, organizationId, actorId, tempDirectory);
            var request = new MemberXmlExportRequest(new MemberListQuery(), [member.MemberId], true);
            var response = await controller.ExportXml(request, default);
            var objectResult = Assert.IsType<ObjectResult>(response);
            Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
            var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
            Assert.Equal("XML-Export nicht möglich", problem.Title);
            Assert.Contains("contacts.read", problem.Detail);
            Assert.Contains("finance.read", problem.Detail);
            Assert.Contains("administration.read", problem.Detail);
            Assert.Empty(Directory.GetFiles(tempDirectory));
            Assert.Empty(db.AuditEntries.ToList());
        }
        finally
        {
            if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true);
        }
    }

    /// <summary>Verlangt vor dem XML-Export die ausdrückliche Bestätigung des Hinweises auf sensible Daten.</summary>
    [Fact]
    public async Task XmlExportRequiresExplicitConfirmation()
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tempDirectory = CreateTempDirectory();
        try
        {
            var member = Member(organizationId, "Ada", "Lovelace");
            await using var db = await CreateDatabaseAsync(organizationId, actorId,
                "members.read", "contacts.read", "finance.read", "administration.read");
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var controller = CreateController(db, organizationId, actorId, tempDirectory);
            var request = new MemberXmlExportRequest(new MemberListQuery(), [member.MemberId], false);
            var response = await controller.ExportXml(request, default);
            var problem = Assert.IsType<ValidationProblemDetails>(
                Assert.IsType<ObjectResult>(response).Value);
            Assert.Contains("Confirmed", problem.Errors.Keys);
            Assert.Empty(Directory.GetFiles(tempDirectory));
            Assert.Empty(db.AuditEntries.ToList());
        }
        finally
        {
            if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true);
        }
    }

    /// <summary>Erlaubt mehr als 1.000 ausgewählte Mitglieder für XML und CSV.</summary>
    [Fact]
    public async Task ExportAllowsMoreThanOneThousandSelectedMembers()
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tempDirectory = CreateTempDirectory();
        try
        {
            var member = Member(organizationId, "Ada", "Lovelace");
            await using var db = await CreateDatabaseAsync(organizationId, actorId,
                "members.read", "contacts.read", "finance.read", "administration.read");
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var ids = new List<Guid> { member.MemberId };
            while (ids.Count < 1001) ids.Add(Guid.NewGuid());
            var controller = CreateController(db, organizationId, actorId, tempDirectory);
            var xmlResponse = await controller.ExportXml(
                new MemberXmlExportRequest(new MemberListQuery(), ids, true), default);
            var xmlResult = Assert.IsType<FileStreamResult>(xmlResponse);
            await using (var stream = xmlResult.FileStream)
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var xml = await reader.ReadToEndAsync();
                Assert.Contains(member.MemberId.ToString(), xml);
            }
            var csvResponse = await controller.Export(
                new MemberExportRequest(new MemberListQuery(), ids, ["firstName"]), default);
            var csvResult = Assert.IsType<FileStreamResult>(csvResponse);
            await using (var stream = csvResult.FileStream)
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var csv = await reader.ReadToEndAsync();
                Assert.Contains("Ada", csv);
            }
            Assert.Empty(Directory.GetFiles(tempDirectory));
        }
        finally
        {
            if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true);
        }
    }

    /// <summary>Meldet einen technischen Erstellungsfehler und hinterlässt keine temporäre Datei.</summary>
    [Fact]
    public async Task XmlExportFailureReturnsErrorAndLeavesNoTemporaryFile()
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tempDirectory = CreateTempDirectory();
        try
        {
            var member = Member(organizationId, "Bad\u0001Name", "Lovelace");
            await using var db = await CreateDatabaseAsync(organizationId, actorId,
                "members.read", "contacts.read", "finance.read", "administration.read");
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var controller = CreateController(db, organizationId, actorId, tempDirectory);
            var response = await controller.ExportXml(
                new MemberXmlExportRequest(new MemberListQuery(), [member.MemberId], true), default);
            var objectResult = Assert.IsType<ObjectResult>(response);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
            Assert.Equal("Export fehlgeschlagen", problem.Title);
            Assert.Contains("keine Datei bereitgestellt", problem.Detail);
            Assert.Empty(Directory.GetFiles(tempDirectory));
            Assert.Empty(db.AuditEntries.ToList());
        }
        finally
        {
            if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true);
        }
    }

    /// <summary>Der Hauptverein bildet die Mitgliedschaft ab und erscheint deshalb nicht als eigene Gruppenzuordnung.</summary>
    [Fact]
    public async Task XmlExportOmitsMainGroupFromGroupAssignments()
    {
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tempDirectory = CreateTempDirectory();
        try
        {
            var member = Member(organizationId, "Ada", "Lovelace");
            member.EntryDate = new DateOnly(2020, 1, 1);
            var mainGroup = new Group
            {
                GroupId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Name = "Hauptverein",
                IsMainGroup = true
            };
            var department = new Group
            {
                GroupId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Name = "Tennis"
            };
            await using var db = await CreateDatabaseAsync(organizationId, actorId,
                "members.read", "contacts.read", "finance.read", "administration.read");
            db.Members.Add(member);
            db.Groups.AddRange(mainGroup, department);
            db.GroupAssignments.AddRange(
                new GroupAssignment
                {
                    GroupAssignmentId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    GroupId = mainGroup.GroupId,
                    MemberId = member.MemberId,
                    ValidFrom = new DateOnly(2020, 1, 1)
                },
                new GroupAssignment
                {
                    GroupAssignmentId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    GroupId = department.GroupId,
                    MemberId = member.MemberId,
                    ValidFrom = new DateOnly(2021, 1, 1)
                });
            await db.SaveChangesAsync();

            var controller = CreateController(db, organizationId, actorId, tempDirectory);
            var response = await controller.ExportXml(
                new MemberXmlExportRequest(new MemberListQuery(), [member.MemberId], true), default);
            var result = Assert.IsType<FileStreamResult>(response);
            XDocument document;
            await using (var stream = result.FileStream)
            {
                document = await XDocument.LoadAsync(stream, LoadOptions.None, default);
            }

            var groups = Assert.Single(
                document.Descendants("Member").Single().Element("Groups")!.Elements("Group"));
            Assert.Equal("Tennis", groups.Element("Name")?.Value);
        }
        finally
        {
            if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true);
        }
    }

    /// <summary>Erstellt eine In-Memory-Datenbank mit Organisation, aktivem Konto und den angegebenen Rollenrechten.</summary>
    private static async Task<WeVereinDbContext> CreateDatabaseAsync(
        Guid organizationId, Guid actorId, params string[] permissions)
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new WeVereinDbContext(options);
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein" });
        db.Users.Add(new Administrator
        {
            Id = actorId,
            OrganizationId = organizationId,
            UserName = "admin@example.invalid",
            Email = "admin@example.invalid",
            EmailConfirmed = true,
            Status = "Active"
        });
        var role = new OrganizationRole
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = "Export",
            Permissions = JsonSerializer.Serialize(permissions)
        };
        db.OrganizationRoles.Add(role);
        db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
        {
            OrganizationId = organizationId,
            AdministratorId = actorId,
            RoleId = role.RoleId
        });
        await db.SaveChangesAsync();
        return db;
    }

    /// <summary>Erstellt einen Controller mit Testkontext und temporärem Exportverzeichnis.</summary>
    private static MembersController CreateController(
        WeVereinDbContext db, Guid organizationId, Guid actorId, string tempDirectory)
    {
        var controller = new MembersController(db, new MemberXmlExportService(db, tempDirectory));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim("organization_id", organizationId.ToString()),
                    new Claim(ClaimTypes.NameIdentifier, actorId.ToString())
                ], "test"))
            }
        };
        return controller;
    }

    /// <summary>Legt einen eindeutigen temporären Testordner an.</summary>
    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"weverein-xml-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Erstellt ein minimales Vereinsmitglied für Exporttests.</summary>
    private static Member Member(Guid organizationId, string? firstName, string? lastName) => new()
    {
        MemberId = Guid.NewGuid(),
        OrganizationId = organizationId,
        MemberType = "Person",
        FirstName = firstName,
        LastName = lastName,
        Status = "Active"
    };
}
