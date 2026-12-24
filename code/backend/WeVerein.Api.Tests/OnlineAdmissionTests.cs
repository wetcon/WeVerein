using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Online-Aufnahmeformulare und Aufnahmeanträge.</summary>
public sealed class OnlineAdmissionTests
{
    /// <summary>Prüft Formularveröffentlichung, öffentliche Einreichung, Bestätigungslog, Idempotenz und Antragsentscheidung.</summary>
    [Fact]
    public async Task AdmissionFormSubmissionApprovalAndRejectionWorkEndToEnd()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId);
        var departmentId = Guid.NewGuid();
        var departmentWithoutContributionId = Guid.NewGuid();
        var hiddenDepartmentId = Guid.NewGuid();
        var inactiveDepartmentId = Guid.NewGuid();
        var mainContributionId = Guid.NewGuid();
        var departmentContributionId = Guid.NewGuid();
        db.Groups.AddRange(
            new Group { GroupId = departmentId, OrganizationId = organizationId, Name = "Fußball", IsActive = true, ShowInAdmissionForm = true },
            new Group { GroupId = departmentWithoutContributionId, OrganizationId = organizationId, Name = "Ehrenamt", IsActive = true, ShowInAdmissionForm = true },
            new Group { GroupId = hiddenDepartmentId, OrganizationId = organizationId, Name = "Intern", IsActive = true, ShowInAdmissionForm = false },
            new Group { GroupId = inactiveDepartmentId, OrganizationId = organizationId, Name = "Pausiert", IsActive = false, ShowInAdmissionForm = true });
        db.ContributionGroups.AddRange(
            new ContributionGroup
            {
                ContributionGroupId = mainContributionId, OrganizationId = organizationId, Name = "Hauptbeitrag",
                AnnualAmount = 120m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main"
            },
            new ContributionGroup
            {
                ContributionGroupId = departmentContributionId, OrganizationId = organizationId, Name = "Fußballbeitrag",
                AnnualAmount = 60m, Currency = "EUR", EntryRule = "FullYear", IsActive = true,
                Scope = "Group", GroupId = departmentId, IsMandatory = true
            });
        await db.SaveChangesAsync();
        var sender = new TestSender();
        var service = new AdmissionService(db, sender);
        var fields = new[]
        {
            new AdmissionFormField("firstName", "Vorname", true),
            new AdmissionFormField("lastName", "Nachname", true),
            new AdmissionFormField("primaryEmail", "E-Mail-Adresse", true),
            new AdmissionFormField("birthDate", "Geburtsdatum", false),
            new AdmissionFormField("freeText", "Freitext", false),
            new AdmissionFormField("iban", "IBAN", false),
            new AdmissionFormField("accountHolder", "Kontoinhaber", false),
            new AdmissionFormField("bic", "BIC", false),
            new AdmissionFormField("sepaMandateConsent", "Zustimmung als SEPA-Mandat", false)
        };

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateFormAsync(organizationId, actorId,
            new AdmissionFormRequest("Unvollständig", [new AdmissionFormField("phone", "Telefon", true)], null, true, null),
            CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateFormAsync(organizationId, actorId,
            new AdmissionFormRequest("Zu lang", fields, null, false, null, new string('x', 4001)),
            CancellationToken.None));
        var form = await service.CreateFormAsync(organizationId, actorId,
            new AdmissionFormRequest("Mitglied werden", fields, null, false, null, "Bitte vollständig ausfüllen."),
            CancellationToken.None);
        Assert.False(form.IsPublished);
        Assert.Equal("Bitte vollständig ausfüllen.", form.FreeText);
        Assert.Null(await service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?> { ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid" }, null),
            CancellationToken.None));
        form = (await service.UpdateFormAsync(organizationId, actorId, form.AdmissionFormId,
            new AdmissionFormRequest("Mitglied werden", fields, null, true, null), CancellationToken.None))!;
        Assert.True(form.IsPublished);
        var publicForm = await service.GetPublicFormAsync(form.AdmissionFormId, CancellationToken.None);
        Assert.NotNull(publicForm);
        Assert.Equal("Testverein", publicForm!.OrganizationName);
        Assert.Equal(9, publicForm.Fields.Count);
        Assert.Contains(publicForm.Fields, field => field.Key == "freeText" && field.Type == "textarea");
        Assert.Equal("Bitte vollständig ausfüllen.", publicForm.FreeText);
        Assert.Equal(2, publicForm.Departments.Count);
        Assert.Contains(publicForm.Departments, department => department.DepartmentId == departmentId &&
            department.Contributions.Any(contribution => contribution.ContributionGroupId == departmentContributionId));
        Assert.DoesNotContain(publicForm.Departments, department => department.DepartmentId == hiddenDepartmentId);
        Assert.DoesNotContain(publicForm.Departments, department => department.DepartmentId == inactiveDepartmentId);
        Assert.DoesNotContain(publicForm.Departments, department => department.Name == "Intern");
        Assert.DoesNotContain("TargetGroupId", System.Text.Json.JsonSerializer.Serialize(publicForm));

        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ungültig"
            }, null), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid"
            }, null), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["departmentIds"] = departmentId.ToString()
            }, null), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["departmentIds"] = $"{departmentId},{hiddenDepartmentId}", ["contributionConsent"] = "true"
            }, null), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["iban"] = "DE00000000000000000000", ["accountHolder"] = "Ada Lovelace"
            }, null), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["iban"] = "DE89370400440532013000", ["accountHolder"] = "Ada Lovelace", ["bic"] = "XX"
            }, null), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["sepaMandateConsent"] = "true"
            }, null), CancellationToken.None));
        var submission = await service.SubmitAsync(form.AdmissionFormId, new AdmissionSubmissionRequest(
            new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["birthDate"] = "1815-12-10", ["freeText"] = "Bitte um Aufnahme",
                ["departmentIds"] = $"{departmentId},{departmentWithoutContributionId}", ["contributionConsent"] = "true",
                ["iban"] = "de89 3704 0044 0532 0130 00",
                ["accountHolder"] = "Ada Lovelace", ["bic"] = "cobadeffxxx", ["sepaMandateConsent"] = "true"
            }, "key-1"), CancellationToken.None);
        Assert.NotNull(submission);
        var storedBeforeDuplicate = await db.AdmissionRequests.AsNoTracking().SingleAsync(item =>
            item.AdmissionRequestId == submission!.AdmissionRequestId);
        Assert.Contains("Bitte um Aufnahme", storedBeforeDuplicate.MemberData);
        Assert.Contains(departmentId.ToString(), storedBeforeDuplicate.MemberData);
        Assert.Contains(departmentWithoutContributionId.ToString(), storedBeforeDuplicate.MemberData);
        Assert.Contains(departmentId.ToString(), storedBeforeDuplicate.DepartmentIds);
        Assert.Contains(departmentWithoutContributionId.ToString(), storedBeforeDuplicate.DepartmentIds);
        Assert.Equal(departmentId, storedBeforeDuplicate.TargetGroupId);
        Assert.NotNull(submission);
        Assert.Equal("Open", submission!.Status);
        Assert.Equal("Sent", submission.ConfirmationEmailStatus);
        Assert.False(submission.AlreadySubmitted);
        var duplicate = await service.SubmitAsync(form.AdmissionFormId, new AdmissionSubmissionRequest(
            new Dictionary<string, string?>
            {
                ["firstName"] = "Ada", ["lastName"] = "Lovelace", ["primaryEmail"] = "ada@example.invalid",
                ["departmentIds"] = $"{departmentId},{departmentWithoutContributionId}", ["contributionConsent"] = "true"
            }, "key-1"), CancellationToken.None);
        Assert.True(duplicate!.AlreadySubmitted);
        Assert.Equal(submission.AdmissionRequestId, duplicate.AdmissionRequestId);
        Assert.Single(await db.AdmissionRequests.ToListAsync());
        Assert.Single(await db.EmailLogs.Where(log => log.Module == "integrations").ToListAsync());
        var log = await db.EmailLogs.SingleAsync();
        Assert.Equal("AdmissionRequest", log.RelatedEntityType);
        Assert.Equal(submission.AdmissionRequestId, log.RelatedEntityId);
        Assert.Equal("Sent", log.Status);
        var submissionMessage = Assert.Single(sender.Messages);
        Assert.Equal("ada@example.invalid", submissionMessage.Recipient);
        Assert.Contains("Bestätigung Ihres Mitgliedsantrags", submissionMessage.Subject);

        var openRequests = await service.ListRequestsAsync(organizationId, "Open", CancellationToken.None);
        Assert.Single(openRequests);
        var entryDate = new DateOnly(2026, 1, 15);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ApproveRequestAsync(
            organizationId, actorId, submission.AdmissionRequestId,
            new AdmissionDecisionRequest("Aufgenommen", entryDate), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ApproveRequestAsync(
            organizationId, actorId, submission.AdmissionRequestId,
            new AdmissionDecisionRequest("Aufgenommen", entryDate, departmentContributionId), CancellationToken.None));
        var mainContributionBeforeApproval = await db.ContributionGroups.SingleAsync(item =>
            item.ContributionGroupId == mainContributionId);
        mainContributionBeforeApproval.IsActive = false;
        await db.SaveChangesAsync();
        var approved = await service.ApproveRequestAsync(organizationId, actorId, submission.AdmissionRequestId,
            new AdmissionDecisionRequest("Aufgenommen", entryDate, mainContributionId), CancellationToken.None);
        Assert.Equal("Approved", approved!.Status);
        Assert.Equal(actorId, approved.ReviewedBy);
        Assert.NotNull(approved.ReviewedAt);
        Assert.NotNull(approved.MemberId);
        var member = await db.Members.Include(item => item.Memberships).SingleAsync(item => item.MemberId == approved.MemberId);
        Assert.Equal("Ada", member.FirstName);
        Assert.Equal("ada@example.invalid", member.PrimaryEmail);
        Assert.Equal(entryDate, member.EntryDate);
        var storedSubmission = await db.AdmissionRequests.SingleAsync(item => item.AdmissionRequestId == submission.AdmissionRequestId);
        Assert.Contains(member.Memberships, membership => membership.Status == "Active" && membership.StartDate == entryDate);
        var memberGroupAssignments = await db.GroupAssignments.Where(item => item.MemberId == member.MemberId).ToListAsync();
        Assert.Contains(memberGroupAssignments, assignment => assignment.GroupId == departmentId && assignment.ValidFrom == entryDate);
        Assert.Contains(memberGroupAssignments, assignment => assignment.GroupId == departmentWithoutContributionId && assignment.ValidFrom == entryDate);
        var mainGroupId = (await db.Groups.AsNoTracking().SingleAsync(item => item.OrganizationId == organizationId &&
            item.IsMainGroup)).GroupId;
        var contributionAssignments = await db.ContributionGroupAssignments
            .Where(item => item.MemberId == member.MemberId).ToListAsync();
        Assert.Contains(contributionAssignments, assignment => assignment.ContributionGroupId == mainContributionId &&
            assignment.GroupId == mainGroupId && assignment.ValidFrom == entryDate);
        Assert.Contains(contributionAssignments, assignment => assignment.ContributionGroupId == departmentContributionId &&
            assignment.GroupId == departmentId && assignment.ValidFrom == entryDate);
        Assert.Contains(departmentId.ToString(), member.GroupIds);
        Assert.Contains(departmentWithoutContributionId.ToString(), member.GroupIds);
        var bankAccount = await db.MemberBankAccounts.SingleAsync(item => item.PayerMemberId == member.MemberId);
        Assert.Equal("DE89370400440532013000", bankAccount.Iban);
        Assert.Equal("Ada Lovelace", bankAccount.AccountHolder);
        Assert.Equal("COBADEFFXXX", bankAccount.Bic);
        Assert.Null(bankAccount.ExternalPayerId);
        Assert.False(member.HasNoBankAccount);
        var mandate = await db.DirectDebitMandates.SingleAsync(item => item.PayerMemberId == member.MemberId);
        Assert.Equal(bankAccount.MemberBankAccountId, mandate.MemberBankAccountId);
        Assert.Equal("Active", mandate.Status);
        Assert.Equal("Online", mandate.SourceIndicator);
        Assert.False(mandate.RequiresReview);
        Assert.Equal(DateOnly.FromDateTime(storedSubmission.SubmittedAt.UtcDateTime), mandate.GrantedAt);
        Assert.Equal(DateOnly.FromDateTime(storedSubmission.SubmittedAt.UtcDateTime), mandate.ValidFrom);
        Assert.StartsWith("MP-", mandate.MandateReference);
        Assert.Contains("DE89370400440532013000", mandate.AuthorizationEvidence);
        Assert.Contains("Ada Lovelace", mandate.AuthorizationEvidence);
        Assert.Contains(mandate.MandateReference, mandate.AuthorizationEvidence);
        Assert.Contains(await db.AuditEntries.Where(item => item.OrganizationId == organizationId).ToListAsync(),
            entry => entry.Action == "AdmissionReviewed");
        Assert.Equal(2, sender.Messages.Count);
        var approvalMessage = sender.Messages[1];
        Assert.Equal("ada@example.invalid", approvalMessage.Recipient);
        Assert.Contains("Ihre Aufnahme als Mitglied", approvalMessage.Subject);
        Assert.Contains("Name: Lovelace", approvalMessage.Body);
        Assert.Contains("Vorname: Ada", approvalMessage.Body);
        Assert.Contains($"Mitgliedsnummer: {member.MemberNumber}", approvalMessage.Body);
        Assert.Contains("Beitrag: Hauptbeitrag", approvalMessage.Body);
        Assert.Contains("Abteilungen: Fußball, Ehrenamt", approvalMessage.Body);
        Assert.Contains($"Mandatsreferenz: {mandate.MandateReference}", approvalMessage.Body);
        Assert.DoesNotContain("DE89370400440532013000", approvalMessage.Body);
        Assert.DoesNotContain("1815-12-10", approvalMessage.Body);
        Assert.DoesNotContain("COBADEFFXXX", approvalMessage.Body);
        Assert.DoesNotContain("Bitte um Aufnahme", approvalMessage.Body);
        Assert.DoesNotContain("ada@example.invalid", approvalMessage.Body);
        var integrationLogs = await db.EmailLogs.Where(item => item.Module == "integrations")
            .OrderBy(item => item.SentAt).ToListAsync();
        Assert.Equal(2, integrationLogs.Count);
        var approvalLog = integrationLogs.Single(item => item.Subject == approvalMessage.Subject);
        Assert.Equal("Sent", approvalLog.Status);
        Assert.Equal("AdmissionRequest", approvalLog.RelatedEntityType);
        Assert.Equal(submission.AdmissionRequestId, approvalLog.RelatedEntityId);
        Assert.Equal("ada@example.invalid", approvalLog.Recipient);
        Assert.Contains("Abteilungen: Fußball, Ehrenamt", approvalLog.Body);
        Assert.Contains($"Mandatsreferenz: {mandate.MandateReference}", approvalLog.Body);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveRequestAsync(
            organizationId, actorId, submission.AdmissionRequestId, new AdmissionDecisionRequest(null, null), CancellationToken.None));
        Assert.Equal(1, await db.Members.CountAsync(item => item.OrganizationId == organizationId));

        var second = await service.SubmitAsync(form.AdmissionFormId, new AdmissionSubmissionRequest(
            new Dictionary<string, string?>
            {
                ["firstName"] = "Grace", ["lastName"] = "Hopper", ["primaryEmail"] = "grace@example.invalid",
                ["departmentId"] = departmentWithoutContributionId.ToString(), ["contributionConsent"] = "false",
                ["iban"] = "DE89370400440532013000", ["accountHolder"] = "Grace Hopper", ["bic"] = "COBADEFFXXX",
                ["sepaMandateConsent"] = "false"
            }, "key-2"), CancellationToken.None);
        var storedSecond = await db.AdmissionRequests.AsNoTracking().SingleAsync(item => item.AdmissionRequestId == second!.AdmissionRequestId);
        Assert.Contains(departmentWithoutContributionId.ToString(), storedSecond.MemberData);
        Assert.Equal(departmentWithoutContributionId, storedSecond.TargetGroupId);
        Assert.DoesNotContain("DE89370400440532013000", storedSecond.MemberData);
        Assert.DoesNotContain("Grace Hopper", storedSecond.MemberData);
        Assert.DoesNotContain("COBADEFFXXX", storedSecond.MemberData);
        var rejected = await service.RejectRequestAsync(organizationId, actorId, second!.AdmissionRequestId,
            new AdmissionDecisionRequest("Nicht aufgenommen", null), CancellationToken.None);
        Assert.Equal("Rejected", rejected!.Status);
        Assert.Null(rejected.MemberId);
        Assert.Equal(1, await db.Members.CountAsync(item => item.OrganizationId == organizationId));
        Assert.Equal(1, await db.MemberBankAccounts.CountAsync(item => item.OrganizationId == organizationId));
        Assert.Equal(1, await db.DirectDebitMandates.CountAsync(item => item.OrganizationId == organizationId));
        Assert.Single(await service.ListRequestsAsync(organizationId, "Rejected", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListRequestsAsync(organizationId, "Invalid", CancellationToken.None));

        var closedForm = await service.UpdateFormAsync(organizationId, actorId, form.AdmissionFormId,
            new AdmissionFormRequest("Mitglied werden", fields, null, false, null), CancellationToken.None);
        Assert.False(closedForm!.IsPublished);
        Assert.Null(await service.SubmitAsync(form.AdmissionFormId, new AdmissionSubmissionRequest(
            new Dictionary<string, string?> { ["firstName"] = "Linus", ["lastName"] = "Test", ["primaryEmail"] = "linus@example.invalid" },
            "key-3"), CancellationToken.None));
        Assert.Contains(await db.AuditEntries.Where(entry => entry.OrganizationId == organizationId).ToListAsync(),
            entry => entry.Action == "AdmissionFormPublished");
    }

    /// <summary>Prüft, dass ein fehlgeschlagener Versand der Aufnahmebestätigung protokolliert wird und die Übernahme bestehen bleibt.</summary>
    [Fact]
    public async Task ApprovalEmailFailureIsLoggedWithoutRollingBackMember()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId);
        var departmentId = Guid.NewGuid();
        var mainContributionId = Guid.NewGuid();
        db.Groups.Add(new Group
        {
            GroupId = departmentId, OrganizationId = organizationId, Name = "Tennis",
            IsActive = true, ShowInAdmissionForm = true
        });
        db.ContributionGroups.Add(new ContributionGroup
        {
            ContributionGroupId = mainContributionId, OrganizationId = organizationId, Name = "Hauptbeitrag",
            AnnualAmount = 100m, Currency = "EUR", EntryRule = "FullYear", IsActive = true, Scope = "Main"
        });
        await db.SaveChangesAsync();
        var form = await new AdmissionService(db, new TestSender()).CreateFormAsync(organizationId, actorId,
            new AdmissionFormRequest("Aufnahme", [
                new AdmissionFormField("firstName", "Vorname", true),
                new AdmissionFormField("primaryEmail", "E-Mail", true)
            ], null, true, null), CancellationToken.None);
        var submission = await new AdmissionService(db, new TestSender()).SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Fehler", ["primaryEmail"] = "fehler@example.invalid",
                ["departmentIds"] = departmentId.ToString()
            }, "approval-mail-fail"), CancellationToken.None);

        var approved = await new AdmissionService(db, new FailingSender()).ApproveRequestAsync(
            organizationId, actorId, submission!.AdmissionRequestId,
            new AdmissionDecisionRequest("Aufgenommen", new DateOnly(2026, 2, 1), mainContributionId),
            CancellationToken.None);

        Assert.Equal("Approved", approved!.Status);
        Assert.NotNull(approved.MemberId);
        var failedLog = await db.EmailLogs.SingleAsync(item => item.Module == "integrations" &&
            item.Recipient == "fehler@example.invalid" && item.Status == "Failed");
        Assert.Equal("AdmissionRequest", failedLog.RelatedEntityType);
        Assert.Equal(submission.AdmissionRequestId, failedLog.RelatedEntityId);
        Assert.Contains("SMTP", failedLog.ErrorMessage);
        Assert.Contains("Abteilungen: Tennis", failedLog.Body);
        Assert.DoesNotContain("Mandatsreferenz:", failedLog.Body);
        Assert.Equal(1, await db.Members.CountAsync(item => item.OrganizationId == organizationId));
    }

    /// <summary>Prüft Formularfehler, Bestätigungsprotokoll und das Verhalten bei SMTP-Fehlern.</summary>
    [Fact]
    public async Task AdmissionSubmissionLogsFailedConfirmationAndRejectsInvalidFields()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedAdministrator(db, organizationId, actorId);
        var departmentId = Guid.NewGuid();
        db.Groups.Add(new Group
        {
            GroupId = departmentId, OrganizationId = organizationId, Name = "Allgemein",
            IsActive = true, ShowInAdmissionForm = true
        });
        await db.SaveChangesAsync();
        var form = await new AdmissionService(db, new TestSender()).CreateFormAsync(organizationId, actorId,
            new AdmissionFormRequest("Aufnahme", [
                new AdmissionFormField("firstName", "Vorname", true),
                new AdmissionFormField("primaryEmail", "E-Mail", true)
            ], null, true, null), CancellationToken.None);
        await new AdmissionService(db, new FailingSender()).SubmitAsync(form.AdmissionFormId,
            new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Fehler", ["primaryEmail"] = "fehler@example.invalid",
                ["departmentId"] = departmentId.ToString()
            }, "fail-key"), CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(() => new AdmissionService(db, new TestSender()).SubmitAsync(
            form.AdmissionFormId, new AdmissionSubmissionRequest(new Dictionary<string, string?>
            {
                ["firstName"] = "Fehler", ["primaryEmail"] = "fehler@example.invalid", ["unbekannt"] = "x"
            }, null), CancellationToken.None));
        var failedLog = await db.EmailLogs.SingleAsync(log => log.Module == "integrations");
        Assert.Equal("Failed", failedLog.Status);
        Assert.Contains("SMTP", failedLog.ErrorMessage);
        Assert.Equal("AdmissionRequest", failedLog.RelatedEntityType);
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank für die Servicetests.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    /// <summary>Legt eine Vereinorganisation mit Hauptverein an.</summary>
    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId, string name)
    {
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = name, CreatedAt = DateTimeOffset.UtcNow });
        db.Groups.Add(new Group
        {
            GroupId = Guid.NewGuid(), OrganizationId = organizationId, Name = MainGroupService.MainGroupName,
            IsActive = true, IsMainGroup = true
        });
        db.SaveChanges();
    }

    /// <summary>Legt ein Administrationskonto für Auditbeziehungen an.</summary>
    private static void SeedAdministrator(WeVereinDbContext db, Guid organizationId, Guid actorId)
    {
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = $"admin-{actorId}@example.invalid",
            Email = $"admin-{actorId}@example.invalid", NormalizedEmail = $"ADMIN-{actorId}@EXAMPLE.INVALID",
            NormalizedUserName = $"ADMIN-{actorId}@EXAMPLE.INVALID"
        });
        db.SaveChanges();
    }

    /// <summary>Erfasst ausgehende Testnachrichten ohne SMTP-Zugriff.</summary>
    private sealed class TestSender : IEmailSender
    {
        /// <summary>Liste der erfassten Nachrichten mit Empfänger, Betreff und Text.</summary>
        public List<(string Recipient, string Subject, string Body)> Messages { get; } = [];

        /// <summary>Erfasst Empfänger, Betreff und Text einer Nachricht.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken)
        {
            Messages.Add((recipientEmail, subject, body));
            return Task.CompletedTask;
        }
    }

    /// <summary>Simuliert einen fehlgeschlagenen Versand für die Protokollprüfung.</summary>
    private sealed class FailingSender : IEmailSender
    {
        /// <summary>Wirft simuliert einen SMTP-Fehler.</summary>
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("SMTP-Server nicht erreichbar.");
    }
}
