using System.Text;
using System.Threading.Tasks;
using SkiaSharp;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft eigene Profildaten, Portal-Einstellungen, Anträge, Mitgliederlisten und Online-Mandate.</summary>
public sealed class MemberPortalTests
{
    /// <summary>Erlaubt Profiländerungen nur für freigegebene Felder und speichert Benachrichtigungseinstellungen.</summary>
    [Fact]
    public async Task OwnProfileUpdateRespectsVisibleFieldsAndStoresPreferences()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var otherMemberId = Guid.NewGuid();
        var otherAccountId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedMember(db, organizationId, memberId, "Ada", "Lovelace", "ada@example.invalid", memberNumber: 1248);
        SeedMember(db, organizationId, otherMemberId, "Grace", "Hopper", "grace@example.invalid", memberNumber: 7);
        var honor = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehrenmitglied",
            Description = "Verdienste", FeeExemptionScope = "None"
        };
        db.Honors.Add(honor);
        db.MemberHonors.Add(new MemberHonor
        {
            MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId,
            HonorId = honor.HonorId, AwardedAt = new DateOnly(2024, 6, 1)
        });
        db.MemberAccounts.AddRange(
            new MemberAccount
            {
                MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
                Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID"
            },
            new MemberAccount
            {
                MemberAccountId = otherAccountId, OrganizationId = organizationId, MemberId = otherMemberId,
                Email = "grace@example.invalid", NormalizedEmail = "GRACE@EXAMPLE.INVALID"
            });
        await db.SaveChangesAsync();
        var service = new MemberPortalService(db);

        var profile = await service.GetProfileAsync(accountId, CancellationToken.None);
        Assert.Equal("Ada", profile.FirstName);
        Assert.Equal(1248, profile.MemberNumber);
        Assert.DoesNotContain("memberNumber", profile.EditableFields);
        Assert.Contains("phone", profile.EditableFields);
        Assert.Contains("address", profile.EditableFields);
        Assert.DoesNotContain("firstName", profile.EditableFields);
        Assert.True(profile.NotificationSettings["email"]);
        var ownHonor = Assert.Single(profile.Honors!);
        Assert.Equal("Ehrenmitglied", ownHonor.Name);
        Assert.Equal("Verdienste", ownHonor.Description);
        Assert.Equal(new DateOnly(2024, 6, 1), ownHonor.AwardedAt);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateProfileAsync(accountId,
            new MemberPortalProfileUpdateRequest { FirstName = "Neu" }, CancellationToken.None));
        Assert.Equal("Ada", (await db.Members.AsNoTracking().SingleAsync(item => item.MemberId == memberId)).FirstName);
        var updated = await service.UpdateProfileAsync(accountId, new MemberPortalProfileUpdateRequest
        {
            Phone = "+49 123", Address = new MemberAddressRequest { Street = "Neue Straße 1", City = "Berlin", PostalCode = "10115" }
        }, CancellationToken.None);
        Assert.Equal("+49 123", updated.Phone);
        Assert.Equal("Neue Straße 1", updated.Address!.Street);
        Assert.Equal("Grace", (await service.GetProfileAsync(otherAccountId, CancellationToken.None)).FirstName);
        Assert.Equal(7, (await service.GetProfileAsync(otherAccountId, CancellationToken.None)).MemberNumber);
        Assert.Empty((await service.GetProfileAsync(otherAccountId, CancellationToken.None)).Honors!);

        var preferences = await service.UpdateNotificationSettingsAsync(accountId,
            new PortalPreferenceUpdateRequest { NotificationSettings = new Dictionary<string, bool> { ["email"] = false } },
            CancellationToken.None);
        Assert.False(preferences.NotificationSettings["email"]);
        var adminUpdated = await service.UpdateMemberPreferencesAsync(organizationId, memberId,
            new PortalPreferenceUpdateRequest { VisibleProfileFields = ["firstName"] }, CancellationToken.None);
        Assert.Equal(["firstName"], adminUpdated!.VisibleProfileFields);
        var updatedFirst = await service.UpdateProfileAsync(accountId,
            new MemberPortalProfileUpdateRequest { FirstName = "Augusta" }, CancellationToken.None);
        Assert.Equal("Augusta", updatedFirst.FirstName);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateProfileAsync(accountId,
            new MemberPortalProfileUpdateRequest { Phone = "999" }, CancellationToken.None));
        Assert.Null(await service.GetMemberPreferencesAsync(organizationId, Guid.NewGuid(), CancellationToken.None));
    }

    /// <summary>Hält Anträge offen bis zur Entscheidung und übernimmt genehmigte Datenänderungen erst dann.</summary>
    [Fact]
    public async Task MemberRequestsStayOpenUntilApprovalAndApplyDataChange()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedMember(db, organizationId, memberId, "Ada", "Lovelace", "ada@example.invalid");
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID"
        });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            Email = "admin@example.invalid", FirstName = "Admin", LastName = "Konto", Status = "Active"
        });
        await db.SaveChangesAsync();
        var service = new MemberPortalService(db);

        var request = await service.CreateRequestAsync(accountId, new CreateMemberRequestRequest
        {
            RequestType = "DataChange",
            Payload = new Dictionary<string, string?> { ["phone"] = "+49 9876", ["mobile"] = "0170 123" }
        }, CancellationToken.None);
        Assert.Equal("Open", request.Status);
        Assert.NotEqual(default, request.SubmittedAt);
        var stored = await db.Members.AsNoTracking().SingleAsync();
        Assert.Null(stored.Phone);
        Assert.Equal(request.MemberRequestId, Assert.Single(await service.ListOwnRequestsAsync(accountId, CancellationToken.None)).MemberRequestId);
        Assert.Single(await service.ListRequestsAsync(organizationId, "Open", memberId, CancellationToken.None));

        var decided = await service.DecideRequestAsync(organizationId, actorId, request.MemberRequestId,
            new MemberRequestDecisionRequest { Decision = "Approved", Note = "Geprüft" }, CancellationToken.None);
        Assert.Equal("Approved", decided!.Status);
        Assert.Equal(actorId, decided.ReviewedBy);
        Assert.Equal("Admin Konto", decided.ReviewedByName);
        Assert.NotNull(decided.ReviewedAt);
        Assert.Equal("Geprüft", decided.DecisionNote);
        var updated = await db.Members.AsNoTracking().SingleAsync();
        Assert.Equal("+49 9876", updated.Phone);
        Assert.Equal("0170 123", updated.Mobile);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DecideRequestAsync(organizationId, actorId,
            request.MemberRequestId, new MemberRequestDecisionRequest { Decision = "Rejected" }, CancellationToken.None));
        Assert.Contains(await db.AuditEntries.Where(entry => entry.OrganizationId == organizationId).ToListAsync(),
            entry => entry.EntityType == "MemberRequest" && entry.Action == "MemberRequestReviewed" &&
                entry.AdministratorId == actorId && entry.EntityId == request.MemberRequestId);

        var cancellation = await service.CreateRequestAsync(accountId, new CreateMemberRequestRequest
        {
            RequestType = "Cancellation", Payload = new Dictionary<string, string?> { ["note"] = "Zum Jahresende" }
        }, CancellationToken.None);
        var rejected = await service.DecideRequestAsync(organizationId, actorId, cancellation.MemberRequestId,
            new MemberRequestDecisionRequest { Decision = "Rejected" }, CancellationToken.None);
        Assert.Equal("Rejected", rejected!.Status);
        Assert.Null((await db.Members.AsNoTracking().SingleAsync()).ExitDate);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateRequestAsync(accountId,
            new CreateMemberRequestRequest { RequestType = "Unknown" }, CancellationToken.None));
    }

    /// <summary>Speichert IBAN und Online-Mandat nur für das eigene zahlende Mitglied und schützt fremde Daten.</summary>
    [Fact]
    public async Task PaymentDetailsAndMandateStayScopedToOwnPayer()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var adaMemberId = Guid.NewGuid();
        var graceMemberId = Guid.NewGuid();
        var adaAccountId = Guid.NewGuid();
        var graceAccountId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedMember(db, organizationId, adaMemberId, "Ada", "Lovelace", "ada@example.invalid");
        SeedMember(db, organizationId, graceMemberId, "Grace", "Hopper", "grace@example.invalid");
        db.MemberAccounts.AddRange(
            new MemberAccount
            {
                MemberAccountId = adaAccountId, OrganizationId = organizationId, MemberId = adaMemberId,
                Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID"
            },
            new MemberAccount
            {
                MemberAccountId = graceAccountId, OrganizationId = organizationId, MemberId = graceMemberId,
                Email = "grace@example.invalid", NormalizedEmail = "GRACE@EXAMPLE.INVALID"
            });
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment
        {
            OrganizationId = organizationId, MemberId = graceMemberId, PayerMemberId = adaMemberId
        });
        await db.SaveChangesAsync();
        var service = new MemberPortalService(db);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveBankAccountAsync(adaAccountId,
            new MemberBankAccountRequest { Iban = "DE00000000000000000000", AccountHolder = "Ada Lovelace" },
            CancellationToken.None));
        Assert.Empty(await db.MemberBankAccounts.ToListAsync());
        var account = await service.SaveBankAccountAsync(adaAccountId, new MemberBankAccountRequest
        {
            Iban = "de89 3704 0044 0532 0130 00", AccountHolder = "Ada Lovelace", Bic = "COBADEFFXXX", BankName = "Testbank"
        }, CancellationToken.None);
        Assert.Equal("DE89370400440532013000", account.Iban);
        Assert.Equal("Ada Lovelace", account.AccountHolder);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateMandateAsync(adaAccountId,
            new CreateMemberMandateRequest { MemberBankAccountId = Guid.NewGuid() }, CancellationToken.None));
        var mandate = await service.CreateMandateAsync(adaAccountId,
            new CreateMemberMandateRequest { MemberBankAccountId = account.MemberBankAccountId }, CancellationToken.None);
        Assert.Equal("Active", mandate.Status);
        Assert.NotEqual(default, mandate.GrantedAt);
        Assert.True(mandate.HasAuthorizationEvidence);
        Assert.False(mandate.RequiresReview);
        Assert.StartsWith("MP-", mandate.MandateReference);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateMandateAsync(adaAccountId,
            new CreateMemberMandateRequest { MemberBankAccountId = account.MemberBankAccountId }, CancellationToken.None));
        var storedMandate = await db.DirectDebitMandates.AsNoTracking().SingleAsync();
        Assert.Contains("OnlineSEPAMandate", storedMandate.AuthorizationEvidence);
        Assert.Equal(adaMemberId, storedMandate.PayerMemberId);
        Assert.Null(storedMandate.ExternalPayerId);

        var graceAccount = await service.SaveBankAccountAsync(graceAccountId, new MemberBankAccountRequest
        {
            Iban = "DE44500105175407324931", AccountHolder = "Grace Hopper"
        }, CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateMandateAsync(adaAccountId,
            new CreateMemberMandateRequest { MemberBankAccountId = graceAccount.MemberBankAccountId }, CancellationToken.None));
        var adaDetails = await service.GetPaymentDetailsAsync(adaAccountId, CancellationToken.None);
        Assert.Equal(account.MemberBankAccountId, Assert.Single(adaDetails.Accounts).MemberBankAccountId);
        Assert.Equal(mandate.DirectDebitMandateId, Assert.Single(adaDetails.Mandates).DirectDebitMandateId);
        var graceDetails = await service.GetPaymentDetailsAsync(graceAccountId, CancellationToken.None);
        Assert.Equal(graceAccount.MemberBankAccountId, Assert.Single(graceDetails.Accounts).MemberBankAccountId);
        Assert.Empty(graceDetails.Mandates);
    }

    /// <summary>Erzeugt bei parallelen Erstzugriffen genau eine gespeicherte Portal-Einstellung und liefert allen Aufrufern gültige Werte.</summary>
    [Fact]
    public async Task ConcurrentPreferenceReadsCreateSinglePreference()
    {
        var path = Path.Combine(Path.GetTempPath(), $"weverein-portal-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={path};Pooling=False;Default Timeout=30";
        try
        {
            var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connectionString).Options;
            var organizationId = Guid.NewGuid();
            var memberId = Guid.NewGuid();
            var accountId = Guid.NewGuid();
            await using (var setup = new WeVereinDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync();
                SeedOrganization(setup, organizationId, "Testverein");
                SeedMember(setup, organizationId, memberId, "Ada", "Lovelace", "ada@example.invalid");
                setup.MemberAccounts.Add(new MemberAccount
                {
                    MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
                    Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID"
                });
                await setup.SaveChangesAsync();
            }

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reads = Enumerable.Range(0, 8).Select(async _ =>
            {
                await start.Task;
                await using var db = new WeVereinDbContext(options);
                return await new MemberPortalService(db).GetPreferencesAsync(accountId, CancellationToken.None);
            }).ToArray();
            start.SetResult();
            var results = await Task.WhenAll(reads);

            Assert.All(results, result => Assert.True(result.NotificationSettings["email"]));
            await using var verify = new WeVereinDbContext(options);
            Assert.Single(await verify.PortalPreferences.Where(item =>
                item.OrganizationId == organizationId && item.MemberId == memberId).ToListAsync());
        }
        finally
        {
            foreach (var suffix in new[] { "", "-wal", "-shm" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }

    /// <summary>Prüft Pflichtangaben, Belegtypen und Atomarität neuer Auslagenersatz-Anträge.</summary>
    [Fact]
    public async Task ExpenseRequestRequiresNoteAmountAndValidReceiptsAtomically()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedMember(db, organizationId, memberId, "Ada", "Lovelace", "ada@example.invalid");
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID"
        });
        db.Users.Add(new Administrator
        {
            Id = Guid.NewGuid(), OrganizationId = organizationId, UserName = "admin@example.invalid",
            Email = "admin@example.invalid", FirstName = "Admin", LastName = "Konto", Status = "Active"
        });
        await db.SaveChangesAsync();
        var service = new MemberPortalService(db);
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 Testbeleg");
        var jpeg = CreateImageBytes(SKEncodedImageFormat.Jpeg);
        var png = CreateImageBytes(SKEncodedImageFormat.Png);

        var invalidRequests = new[]
        {
            ExpenseRequest("", "45,50", pdf),
            ExpenseRequest(new string('a', 1001), "45,50", pdf),
            ExpenseRequest("Fahrt", "0", pdf),
            ExpenseRequest("Fahrt", "-5", pdf),
            ExpenseRequest("Fahrt", "1000000,00", pdf),
            ExpenseRequest("Fahrt", "12,345", pdf),
            ExpenseRequest("Fahrt", "45,50"),
            ExpenseRequest("Fahrt", "45,50", Enumerable.Repeat(pdf, 6).ToArray()),
            ExpenseRequest("Fahrt", "45,50", png),
            ExpenseRequest("Fahrt", "45,50", Encoding.UTF8.GetBytes("keine PDF")),
        };
        foreach (var invalid in invalidRequests)
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.CreateExpenseRequestAsync(accountId, invalid, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateRequestAsync(accountId,
            new CreateMemberRequestRequest { RequestType = "ExpenseReimbursement" }, CancellationToken.None));
        Assert.Equal(0, await db.MemberRequests.CountAsync());
        Assert.Equal(0, await db.MemberRequestAttachments.CountAsync());
        Assert.True(MemberRequestAttachmentValidator.TryValidate(pdf, out var pdfType, out _, out _));
        Assert.Equal("application/pdf", pdfType);
        var fakePdf = Encoding.ASCII.GetBytes("nur Text");
        Assert.False(MemberRequestAttachmentValidator.TryValidate(fakePdf, out _, out var error, out _));
        Assert.Contains("PDF", error);
        Assert.False(MemberRequestAttachmentValidator.TryValidate(png, out _, out _, out _));
        var oversized = new byte[MemberRequestAttachmentValidator.MaximumSizeBytes + 1];
        "%PDF-"u8.CopyTo(oversized);
        Assert.False(MemberRequestAttachmentValidator.TryValidate(oversized, out _, out _, out var tooLarge));
        Assert.True(tooLarge);

        var created = await service.CreateExpenseRequestAsync(accountId, ExpenseRequest(
            "Fahrt zum Turnier", "45,50", pdf, jpeg), CancellationToken.None);
        Assert.Equal("Open", created.Status);
        Assert.Equal(45.50m, created.Amount);
        Assert.Equal("Fahrt zum Turnier", created.Payload["note"]);
        Assert.Equal(2, created.Attachments!.Count);
        Assert.Contains(created.Attachments, item => item.MimeType == "application/pdf" && item.SizeBytes == pdf.Length);
        Assert.Contains(created.Attachments, item => item.MimeType == "image/jpeg" && item.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));
        var stored = await db.MemberRequestAttachments.AsNoTracking().ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, item => Assert.Null(item.RetainUntil));
        Assert.Equal(created.MemberRequestId, Assert.Single(await db.MemberRequests.AsNoTracking().ToListAsync()).MemberRequestId);
        Assert.Contains(await db.AuditEntries.AsNoTracking().ToListAsync(),
            item => item.Action == "MemberRequestSubmitted" && item.EntityId == created.MemberRequestId);
        Assert.Equal(2, (await db.AuditEntries.AsNoTracking().ToListAsync())
            .Count(item => item.Action == "MemberRequestAttachmentAdded"));
    }

    /// <summary>Prüft Sichtbarkeit, Organisationstrennung, Aufbewahrungsfrist und Hintergrundlöschung von Belegen.</summary>
    [Fact]
    public async Task ExpenseAttachmentsStayScopedAndAreDeletedAfterRetention()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var otherOrganizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var otherMemberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var otherAccountId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedOrganization(db, otherOrganizationId, "Anderer Verein");
        SeedMember(db, organizationId, memberId, "Ada", "Lovelace", "ada@example.invalid");
        SeedMember(db, organizationId, otherMemberId, "Grace", "Hopper", "grace@example.invalid");
        db.MemberAccounts.AddRange(
            new MemberAccount
            {
                MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
                Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID"
            },
            new MemberAccount
            {
                MemberAccountId = otherAccountId, OrganizationId = organizationId, MemberId = otherMemberId,
                Email = "grace@example.invalid", NormalizedEmail = "GRACE@EXAMPLE.INVALID"
            });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            Email = "admin@example.invalid", FirstName = "Admin", LastName = "Konto", Status = "Active"
        });
        await db.SaveChangesAsync();
        var service = new MemberPortalService(db);
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 Beleg");
        var created = await service.CreateExpenseRequestAsync(accountId,
            ExpenseRequest("Fahrt", "10,00", pdf), CancellationToken.None);
        var attachment = Assert.Single(created.Attachments!);

        var own = await service.GetOwnRequestAttachmentAsync(accountId, created.MemberRequestId,
            attachment.MemberRequestAttachmentId, CancellationToken.None);
        Assert.NotNull(own);
        Assert.Equal(pdf, own!.Data);
        Assert.Null(await service.GetOwnRequestAttachmentAsync(otherAccountId, created.MemberRequestId,
            attachment.MemberRequestAttachmentId, CancellationToken.None));
        Assert.Null(await service.GetOwnRequestAttachmentAsync(accountId, created.MemberRequestId,
            Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await service.GetRequestAttachmentAsync(otherOrganizationId, created.MemberRequestId,
            attachment.MemberRequestAttachmentId, CancellationToken.None));
        Assert.NotNull(await service.GetRequestAttachmentAsync(organizationId, created.MemberRequestId,
            attachment.MemberRequestAttachmentId, CancellationToken.None));

        var localToday = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).Date;
        var decided = await service.DecideRequestAsync(organizationId, actorId, created.MemberRequestId,
            new MemberRequestDecisionRequest { Decision = "Rejected" }, CancellationToken.None);
        Assert.NotNull(decided);
        var stored = await db.MemberRequestAttachments.AsNoTracking().SingleAsync();
        Assert.Equal(new DateOnly(localToday.Year + 10, 12, 31), stored.RetainUntil);
        var second = await service.CreateExpenseRequestAsync(accountId,
            ExpenseRequest("Parken", "5,00", pdf), CancellationToken.None);
        var storedAttachments = await db.MemberRequestAttachments.ToListAsync();
        Assert.Equal(2, storedAttachments.Count);
        var expired = storedAttachments.Single(item => item.MemberRequestId == created.MemberRequestId);
        var kept = storedAttachments.Single(item => item.MemberRequestId == second.MemberRequestId);
        expired.RetainUntil = DateOnly.FromDateTime(localToday.AddDays(-1));
        kept.RetainUntil = DateOnly.FromDateTime(localToday.AddDays(1));
        await db.SaveChangesAsync();

        var deleted = await new MemberRequestRetentionService(db).DeleteExpiredAsync(CancellationToken.None);
        Assert.Equal(1, deleted);
        var remaining = await db.MemberRequestAttachments.AsNoTracking().SingleAsync();
        Assert.Equal(second.MemberRequestId, remaining.MemberRequestId);
        Assert.Equal(2, await db.MemberRequests.CountAsync());
        Assert.Contains(await db.AuditEntries.AsNoTracking().ToListAsync(),
            item => item.Action == "MemberRequestAttachmentDeleted" &&
                item.EntityId == expired.MemberRequestAttachmentId);
    }

    /// <summary>Entkoppelt Belege bei Mitgliedslöschung, bewahrt sie bis zur Frist und schützt sie vor Zugriff.</summary>
    [Fact]
    public async Task MemberDeletionRetainsRequestAttachmentsUntilRetentionEnds()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedMember(db, organizationId, memberId, "Ada", "Lovelace", "ada@example.invalid");
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID"
        });
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            Email = "admin@example.invalid", FirstName = "Admin", LastName = "Konto", Status = "Active"
        });
        await db.SaveChangesAsync();
        var service = new MemberPortalService(db);
        var created = await service.CreateExpenseRequestAsync(accountId,
            ExpenseRequest("Fahrt", "12,00", Encoding.ASCII.GetBytes("%PDF-1.7 Beleg")), CancellationToken.None);
        var localToday = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).Date;

        var deleted = await new RecycleBinService(db).DeleteMemberAsync(organizationId, actorId, memberId, true,
            CancellationToken.None);
        Assert.True(deleted);
        var retained = await db.MemberRequestAttachments.AsNoTracking().SingleAsync();
        Assert.Null(retained.MemberRequestId);
        Assert.Equal(new DateOnly(localToday.Year + 10, 12, 31), retained.RetainUntil);
        Assert.Equal(0, await db.MemberRequests.CountAsync());
        Assert.Null(await service.GetRequestAttachmentAsync(organizationId, created.MemberRequestId,
            created.Attachments![0].MemberRequestAttachmentId, CancellationToken.None));
        Assert.Contains(await db.AuditEntries.AsNoTracking().ToListAsync(),
            item => item.Action == "MemberRequestAttachmentRetained");
    }

    /// <summary>Erlaubt weiterhin Anzeige und Entscheidung bestehender Auslagenersatz-Anträge ohne neue Pflichtangaben.</summary>
    [Fact]
    public async Task LegacyExpenseRequestWithoutReceiptsRemainsDecidable()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId, "Testverein");
        SeedMember(db, organizationId, memberId, "Ada", "Lovelace", "ada@example.invalid");
        db.Users.Add(new Administrator
        {
            Id = actorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            Email = "admin@example.invalid", FirstName = "Admin", LastName = "Konto", Status = "Active"
        });
        var legacy = new MemberRequest
        {
            MemberRequestId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = memberId,
            RequestType = "ExpenseReimbursement", Payload = "{\"note\":\"Alte Fahrt\"}",
            SubmittedAt = DateTimeOffset.UtcNow.AddYears(-1), Status = "Open"
        };
        db.MemberRequests.Add(legacy);
        await db.SaveChangesAsync();
        var service = new MemberPortalService(db);

        var listed = Assert.Single(await service.ListRequestsAsync(organizationId, "Open", memberId,
            CancellationToken.None));
        Assert.Null(listed.Amount);
        Assert.Empty(listed.Attachments!);
        var decided = await service.DecideRequestAsync(organizationId, actorId, legacy.MemberRequestId,
            new MemberRequestDecisionRequest { Decision = "Approved" }, CancellationToken.None);
        Assert.Equal("Approved", decided!.Status);
    }

    /// <summary>Baut eine gültige oder gezielt ungültige Auslagenersatz-Anfrage für Prüfungen.</summary>
    private static CreateExpenseReimbursementRequest ExpenseRequest(
        string note, string amount, params byte[][] files) => new()
    {
        RequestType = "ExpenseReimbursement",
        Note = note,
        Amount = amount,
        Attachments = files.Select((content, index) => new MemberRequestAttachmentUpload(
            index == 0 ? "beleg.pdf" : $"beleg{index}.jpg", content)).ToArray()
    };

    /// <summary>Erzeugt ein kleines Testbild im angegebenen Format für Belegprüfungen.</summary>
    private static byte[] CreateImageBytes(SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(2, 2);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, 80);
        return encoded.ToArray();
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank für einen Testfall.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    /// <summary>Legt eine Organisation mit fester Zeitzone im Testkontext an.</summary>
    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId, string name) =>
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId,
            Name = name,
            TimeZone = "Europe/Berlin",
            CreatedAt = DateTimeOffset.UtcNow
        });

    /// <summary>Legt ein Mitglied mit optionalem Status oder Löschmarkierung an.</summary>
    private static void SeedMember(
        WeVereinDbContext db, Guid organizationId, Guid memberId, string firstName, string lastName,
        string email, string status = "Active", bool deleted = false, long? memberNumber = null) =>
        db.Members.Add(new Member
        {
            MemberId = memberId,
            OrganizationId = organizationId,
            MemberType = "Person",
            MemberNumber = memberNumber,
            FirstName = firstName,
            LastName = lastName,
            PrimaryEmail = email,
            Status = status,
            IsDeleted = deleted,
            EntryDate = new DateOnly(2020, 1, 1)
        });
}
