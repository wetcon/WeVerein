using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Anmeldung, Sitzungen und Organisationsgrenzen über die HTTP-Pipeline.</summary>
public sealed class AuthenticationTests
{
    private const string Email = "admin@example.invalid";
    private const string Password = "ExamplePassword123!";

    /// <summary>Prüft Upload, Mandantentrennung, Abruf, Entfernung und Auditierung eines Vereinslogos.</summary>
    [Fact]
    public async Task OrganizationLogoLifecycleIsOrganizationScopedAndAudited()
    {
        await using var factory = new TestApplication();
        using var admin = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        var ownImage = await CreatePngAsync(red: 40);
        var foreignImage = await CreatePngAsync(red: 180);
        Guid organizationId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await db.Users.SingleAsync(user => user.Id == administratorId);
            organizationId = administrator.OrganizationId;
            var foreignOrganizationId = Guid.NewGuid();
            db.Organizations.Add(new Organization
            {
                OrganizationId = foreignOrganizationId,
                Name = "Fremder Verein"
            });
            db.OrganizationLogos.Add(new OrganizationLogo
            {
                OrganizationId = foreignOrganizationId,
                ContentType = "image/png",
                ImageData = foreignImage
            });
            Assert.True((await userManager.AddClaimAsync(
                administrator, new Claim("permission", "administration.write"))).Succeeded);
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(admin, Password)).StatusCode);
        var session = await admin.GetFromJsonAsync<AdministratorSessionResponse>("/api/auth/session");
        Assert.Equal("Testverein", session!.OrganizationName);

        using var upload = await UploadLogoAsync(admin, ownImage);
        Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);

        using var logoResponse = await admin.GetAsync("/api/organization/logo");
        Assert.Equal(HttpStatusCode.OK, logoResponse.StatusCode);
        Assert.Equal("image/png", logoResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ownImage, await logoResponse.Content.ReadAsByteArrayAsync());

        var replacementImage = await CreatePngAsync(red: 100);
        using var replacementUpload = await UploadLogoAsync(admin, replacementImage);
        Assert.Equal(HttpStatusCode.NoContent, replacementUpload.StatusCode);
        using var replacementResponse = await admin.GetAsync("/api/organization/logo");
        Assert.Equal(HttpStatusCode.OK, replacementResponse.StatusCode);
        Assert.Equal(replacementImage, await replacementResponse.Content.ReadAsByteArrayAsync());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            Assert.Equal(2, db.AuditEntries.Count(entry => entry.OrganizationId == organizationId &&
                entry.Action == "OrganizationLogoUpdated"));
            Assert.DoesNotContain(db.AuditEntries, entry =>
                entry.ChangeSummary.Contains(Convert.ToBase64String(ownImage), StringComparison.Ordinal));
            Assert.DoesNotContain(db.AuditEntries, entry =>
                entry.ChangeSummary.Contains(Convert.ToBase64String(replacementImage), StringComparison.Ordinal));
        }

        using var deleteResponse = await admin.DeleteAsync("/api/organization/logo");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        using var emptyResponse = await admin.GetAsync("/api/organization/logo");
        Assert.Equal(HttpStatusCode.NoContent, emptyResponse.StatusCode);

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
        Assert.Contains(verifyDb.AuditEntries, entry => entry.OrganizationId == organizationId &&
            entry.Action == "OrganizationLogoRemoved");
        Assert.DoesNotContain(verifyDb.OrganizationLogos, logo => logo.OrganizationId == organizationId);
        Assert.Contains(verifyDb.OrganizationLogos, logo => logo.ImageData.SequenceEqual(foreignImage));
    }

    /// <summary>Prüft die Vereinskennung ohne Sitzung und ihre Unterdrückung bei mehreren Vereinen.</summary>
    [Fact]
    public async Task PublicOrganizationIsAvailableOnlyForSingleOrganization()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        await SeedAdministratorAsync(factory);
        Assert.Equal("""{"name":"Testverein","hasLogo":false}""", await client.GetStringAsync("/api/public/organization"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/public/organization/logo")).StatusCode);

        var image = await CreatePngAsync(red: 40);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var organizationId = (await db.Organizations.SingleAsync()).OrganizationId;
            db.OrganizationLogos.Add(new OrganizationLogo { OrganizationId = organizationId, ContentType = "image/png", ImageData = image });
            await db.SaveChangesAsync();
        }
        Assert.Equal("""{"name":"Testverein","hasLogo":true}""", await client.GetStringAsync("/api/public/organization"));
        using var logo = await client.GetAsync("/api/public/organization/logo");
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(image, await logo.Content.ReadAsByteArrayAsync());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            db.Organizations.Add(new Organization { OrganizationId = Guid.NewGuid(), Name = "Fremder Verein" });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/public/organization")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/public/organization/logo")).StatusCode);
    }

    /// <summary>Prüft Schreibrechte und Ablehnung von ungültigen, zu großen und überdimensionierten Bildern.</summary>
    [Fact]
    public async Task OrganizationLogoWritesRequirePermissionAndValidateImages()
    {
        await using var factory = new TestApplication();
        using var reader = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        var validImage = await CreatePngAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(reader, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await UploadLogoAsync(reader, validImage)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reader.DeleteAsync("/api/organization/logo")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await reader.PostAsync("/api/auth/logout", null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await db.Users.SingleAsync(user => user.Id == administratorId);
            Assert.True((await userManager.AddClaimAsync(
                administrator, new Claim("permission", "administration.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(reader, Password)).StatusCode);

        using var unsupported = await UploadLogoAsync(reader, [1, 2, 3, 4]);
        Assert.Equal(HttpStatusCode.BadRequest, unsupported.StatusCode);

        using var oversized = await UploadLogoAsync(
            reader, new byte[OrganizationLogoImageValidator.MaximumSizeBytes + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);

        using var maximumDimensions = await UploadLogoAsync(
            reader, await CreatePngAsync(width: OrganizationLogoImageValidator.MaximumDimension));
        Assert.Equal(HttpStatusCode.NoContent, maximumDimensions.StatusCode);

        var oversizedDimensions = await CreatePngAsync(width: 2049);
        using var dimensions = await UploadLogoAsync(reader, oversizedDimensions);
        Assert.Equal(HttpStatusCode.BadRequest, dimensions.StatusCode);
    }

    /// <summary>Prüft, dass die drei zulässigen Bildformate gespeichert und mit richtigem Medientyp geliefert werden.</summary>
    [Theory]
    [InlineData(SKEncodedImageFormat.Png, "image/png")]
    [InlineData(SKEncodedImageFormat.Jpeg, "image/jpeg")]
    [InlineData(SKEncodedImageFormat.Webp, "image/webp")]
    public async Task OrganizationLogoAcceptsSupportedFormats(
        SKEncodedImageFormat format, string expectedContentType)
    {
        await using var factory = new TestApplication();
        using var admin = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await db.Users.SingleAsync(user => user.Id == administratorId);
            Assert.True((await userManager.AddClaimAsync(
                administrator, new Claim("permission", "administration.write"))).Succeeded);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(admin, Password)).StatusCode);
        var imageData = await CreateImageAsync(format);
        using var upload = await UploadLogoAsync(admin, imageData);
        Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);

        using var logoResponse = await admin.GetAsync("/api/organization/logo");
        Assert.Equal(HttpStatusCode.OK, logoResponse.StatusCode);
        Assert.Equal(expectedContentType, logoResponse.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>Prüft Verifikation, getrennte Sitzungen, sparsame Zahlerdaten und sofortige Sperrung.</summary>
    [Fact]
    public async Task MemberAccessRequiresVerifiedInvitationAndScopesPayerData()
    {
        await using var factory = new TestApplication();
        using var admin = CreateClient(factory);
        using var memberClient = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        var memberId = Guid.NewGuid(); var dependentId = Guid.NewGuid(); var foreignId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var actor = await db.Users.SingleAsync(item => item.Id == administratorId);
            var organization = await db.Organizations.SingleAsync(item => item.OrganizationId == actor.OrganizationId);
            organization.Settings = """{"portalMemberDirectoryEnabled":true,"portalMemberDirectoryFields":["firstName","lastName"]}""";
            var other = new Organization { OrganizationId = Guid.NewGuid(), Name = "Fremd" };
            db.Organizations.Add(other);
            db.Members.AddRange(
                new Member { MemberId = memberId, OrganizationId = actor.OrganizationId, MemberType = "Person", Status = "Active", PrimaryEmail = "mitglied@example.invalid", FirstName = "Zahler" },
                new Member { MemberId = dependentId, OrganizationId = actor.OrganizationId, MemberType = "Person", Status = "Active", FirstName = "Mia", LastName = "Test", PrimaryEmail = "geheim@example.invalid" },
                new Member { MemberId = foreignId, OrganizationId = other.OrganizationId, MemberType = "Person", Status = "Active", FirstName = "Fremd" });
            db.ContributionPayerAssignments.Add(new ContributionPayerAssignment { OrganizationId = actor.OrganizationId,
                MemberId = dependentId, PayerMemberId = memberId });
            var groupId = Guid.NewGuid();
            db.ContributionGroups.Add(new ContributionGroup { ContributionGroupId = groupId, OrganizationId = actor.OrganizationId,
                Name = "Eigener Beitrag", Currency = "EUR", EntryRule = "FullYear", IsActive = true });
            db.ContributionGroupAssignments.Add(new ContributionGroupAssignment { ContributionGroupAssignmentId = Guid.NewGuid(),
                OrganizationId = actor.OrganizationId, MemberId = memberId, ContributionGroupId = groupId,
                ValidFrom = new DateOnly(2024, 1, 1), EntryRuleAtAssignment = "FullYear", CurrencyAtAssignment = "EUR" });
            await db.SaveChangesAsync();
            Assert.True((await manager.AddClaimAsync(actor, new Claim("permission", "members.read"))).Succeeded);
            Assert.True((await manager.AddClaimAsync(actor, new Claim("permission", "members.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(admin, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync("/api/member-access/payer-members")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync("/api/member-access/contribution-overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.PostAsync($"/api/member-access/members/{memberId}/invite", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/member-access/members/{foreignId}/invite", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/member-access/members/{memberId}/invite", null)).StatusCode);
        var invitations = await admin.GetFromJsonAsync<MemberAccessResponse[]>("/api/member-access/members?status=Invited");
        Assert.Equal(memberId, Assert.Single(invitations!).MemberId);
        var sender = factory.Services.GetRequiredService<TestInvitationSender>();
        Assert.Equal("mitglied@example.invalid", sender.Email);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.PostAsJsonAsync("/api/member-access/login",
            new MemberLoginRequest("mitglied@example.invalid", Password))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await memberClient.PostAsJsonAsync("/api/member-access/accept",
            new AcceptMemberInvitationRequest("nicht-gueltig", Password))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await memberClient.PostAsJsonAsync("/api/member-access/accept",
            new AcceptMemberInvitationRequest(sender.Token!, Password))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await memberClient.PostAsJsonAsync("/api/member-access/accept",
            new AcceptMemberInvitationRequest(sender.Token!, Password))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await memberClient.PostAsJsonAsync("/api/member-access/login",
            new MemberLoginRequest("mitglied@example.invalid", Password))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await memberClient.GetAsync("/api/member-access/member-directory")).StatusCode);
        var response = await memberClient.GetAsync("/api/member-access/payer-members");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("Mia Test", json);
        Assert.DoesNotContain("geheim", json);
        Assert.DoesNotContain("Fremd", json);
        var overviewResponse = await memberClient.GetAsync("/api/member-access/contribution-overview");
        Assert.Equal(HttpStatusCode.OK, overviewResponse.StatusCode);
        Assert.Equal("no-store", overviewResponse.Headers.CacheControl?.ToString());
        var overview = await overviewResponse.Content.ReadFromJsonAsync<MemberContributionOverviewResponse>();
        Assert.NotNull(overview);
        Assert.Null(overview.PayerName);
        Assert.False(overview.LegacyExternalPayer);
        Assert.Equal("Mia Test", Assert.Single(overview.Dependents).Name);
        Assert.Equal("Eigener Beitrag", Assert.Single(overview.Contributions).Name);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var dependent = await db.Members.SingleAsync(item => item.MemberId == dependentId);
            db.ContributionPayerAssignments.Remove(await db.ContributionPayerAssignments.SingleAsync(item => item.MemberId == dependentId));
            db.ContributionPayerAssignments.Add(new ContributionPayerAssignment { OrganizationId = dependent.OrganizationId,
                MemberId = memberId, PayerMemberId = dependentId });
            await db.SaveChangesAsync();
        }
        overview = await memberClient.GetFromJsonAsync<MemberContributionOverviewResponse>("/api/member-access/contribution-overview");
        Assert.Equal("Mia Test", overview!.PayerName);
        Assert.False(overview.LegacyExternalPayer);
        Assert.Empty(overview.Dependents);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var assignment = await db.ContributionPayerAssignments.SingleAsync(item => item.MemberId == memberId);
            var external = new ExternalPayer { ExternalPayerId = Guid.NewGuid(), OrganizationId = assignment.OrganizationId, Name = "Altbestand" };
            db.ExternalPayers.Add(external);
            assignment.PayerMemberId = null;
            assignment.ExternalPayerId = external.ExternalPayerId;
            await db.SaveChangesAsync();
        }
        overview = await memberClient.GetFromJsonAsync<MemberContributionOverviewResponse>("/api/member-access/contribution-overview");
        Assert.Equal("Altbestand", overview!.PayerName);
        Assert.True(overview.LegacyExternalPayer);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/member-access/members/{memberId}/block", null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var audit = await db.AuditEntries.Where(item => item.EntityType == "MemberAccount").ToListAsync();
            Assert.Contains(audit, item => item.Action == "MemberInvited");
            Assert.Contains(audit, item => item.Action == "MemberAccessBlocked");
            Assert.All(audit, item => Assert.DoesNotContain("mitglied@example.invalid", item.ChangeSummary));
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync("/api/member-access/payer-members")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync("/api/member-access/contribution-overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.PostAsJsonAsync("/api/member-access/login",
            new MemberLoginRequest("mitglied@example.invalid", Password))).StatusCode);
        var blocked = await admin.GetFromJsonAsync<MemberAccessResponse[]>("/api/member-access/members?status=Blocked");
        Assert.Equal(memberId, Assert.Single(blocked!).MemberId);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/member-access/members/{memberId}/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync("/api/member-access/payer-members")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await memberClient.PostAsJsonAsync("/api/member-access/login",
            new MemberLoginRequest("mitglied@example.invalid", Password))).StatusCode);
    }

    /// <summary>Schützt erhaltene Finanzdaten und deren bestätigte Nachbearbeitung.</summary>
    [Fact]
    public async Task LegacyPaymentDetailsRemainProtectedAndEditable()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid(); var mandateId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var org = (await db.Users.SingleAsync(item => item.Id == administratorId)).OrganizationId;
            db.Members.Add(new Member { MemberId = memberId, OrganizationId = org, MemberType = "Person", Status = "Active" });
            db.MemberBankAccounts.Add(new MemberBankAccount { MemberBankAccountId = accountId, OrganizationId = org,
                PayerMemberId = memberId, Iban = "DE89370400440532013000" });
            db.DirectDebitMandates.Add(new DirectDebitMandate { DirectDebitMandateId = mandateId, OrganizationId = org,
                PayerMemberId = memberId, MemberBankAccountId = accountId, MandateReference = "REF", Status = "Active" });
            db.DfbNetImportSources.Add(new DfbNetImportSource { DfbNetImportSourceId = Guid.NewGuid(), OrganizationId = org,
                MemberId = memberId, ExternalNumber = "123", SourceData = "{\"Feld\":\"Wert\"}", ImportedAt = DateTimeOffset.UtcNow });
            db.DfbNetImportDrafts.Add(new DfbNetImportDraft { DfbNetImportDraftId = Guid.NewGuid(), OrganizationId = org,
                ExternalNumber = "456", SourceData = "{}", Issues = "[]" });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var path = $"/api/members/{memberId}/payment-details";
        foreach (var permission in new[] { "members.read", "members.write", "administration.read", "finance.read", "finance.write" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"{path}/accounts/{accountId}",
                new DfbNetPaymentCorrectionRequest("version", "bankName", "Neu", true))).StatusCode);
            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", permission))).Succeeded);
        }
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var details = await response.Content.ReadFromJsonAsync<DfbNetPaymentDetailsResponse>();
        Assert.Equal("DE89370400440532013000", Assert.Single(details!.Accounts).Iban);
        Assert.Equal(accountId, Assert.Single(details.Mandates).BankAccountId);
        Assert.Equal("Wert", Assert.Single(details.Sources).Fields["Feld"]);
        var correction = await client.PatchAsJsonAsync($"{path}/accounts/{accountId}",
            new DfbNetPaymentCorrectionRequest(details.Accounts[0].Version, "bankName", "Neu", true));
        Assert.Equal(HttpStatusCode.NoContent, correction.StatusCode);
        Assert.Equal("no-store", correction.Headers.CacheControl?.ToString());
        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
        Assert.Single(await verifyDb.DfbNetImportDrafts.ToListAsync());
        Assert.Single(await verifyDb.DfbNetImportSources.ToListAsync());
        Assert.Equal("Neu", (await verifyDb.MemberBankAccounts.SingleAsync()).BankName);
    }

    /// <summary>Schützt DFBNet-Dateien mit allen erforderlichen Rechten und speichert bei der Vorschau keine Daten.</summary>
    [Fact]
    public async Task DfbNetPreviewRequiresMemberAdministrationAndFinancePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        /// <summary>Sendet eine synthetische CSV-Datei zur Vorschau.</summary>
        async Task<HttpResponseMessage> SendAsync(bool import = false, bool restore = false)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("Mitglieds-Nr;Vorname;Nachname;Geburtsdatum;IBAN\n1;Mia;Beispiel;01.01.2000;DE001234")), "file", "test.csv");
            if (import) form.Add(new StringContent(restore
                ? JsonSerializer.Serialize(new DfbNetImportRequest("invalid", [new(2, "new", [], RestoreMember: true)]), JsonSerializerOptions.Web)
                : "{}"), "decisions");
            return await client.PostAsync(import ? "/api/imports/dfbnet/import" : "/api/imports/dfbnet/preview", form);
        }
        foreach (var permission in new[] { "members.read", "members.write", "administration.read", "finance.read", "finance.write" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync()).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(import: true)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/imports/dfbnet/drafts")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/imports/dfbnet/drafts/{Guid.NewGuid()}")).StatusCode);
            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", permission))).Succeeded);
        }
        var response = await SendAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(import: true, restore: true)).StatusCode);
        var drafts = await client.GetAsync("/api/imports/dfbnet/drafts");
        Assert.Equal(HttpStatusCode.OK, drafts.StatusCode);
        Assert.Equal("no-store", drafts.Headers.CacheControl?.ToString());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var preview = await response.Content.ReadFromJsonAsync<DfbNetPreviewResponse>();
        var ibanIndex = preview!.Columns.ToList().IndexOf("IBAN");
        Assert.True(ibanIndex >= 0);
        Assert.Equal("DE001234", Assert.Single(preview.Members).SourceValues[ibanIndex]);
    }

    /// <summary>Verlangt für Kursläufe Kursberechtigungen sowie Finanzleserecht zum Anzeigen und Finanzschreibrecht für Aktionen.</summary>
    [Fact]
    public async Task CoursePaymentRunsRequireCourseAndFinancePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var planned = new CreateCoursePaymentRunRequest { PlannedCollectionDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) };

        /// <summary>Ergänzt die angegebenen direkten Berechtigungen am Testkonto.</summary>
        async Task AddPermissionsAsync(params string[] permissions)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            foreach (var permission in permissions)
                Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", permission))).Succeeded);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/course-payment-runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/course-payment-runs", planned)).StatusCode);
        await AddPermissionsAsync("courses.read", "courses.write");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/course-payment-runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/course-payment-runs/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/course-payment-runs", planned)).StatusCode);
        await AddPermissionsAsync("finance.read");
        var list = await client.GetAsync("/api/course-payment-runs");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal("no-store", list.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/course-payment-runs/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/course-payment-runs", planned)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.RemoveClaimAsync(administrator!, new Claim("permission", "finance.read"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/course-payment-runs")).StatusCode);
        await AddPermissionsAsync("finance.write");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/course-payment-runs")).StatusCode);
        var created = await client.PostAsJsonAsync("/api/course-payment-runs", planned);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var run = await created.Content.ReadFromJsonAsync<CoursePaymentRunResponse>();
        Assert.NotNull(run);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/course-payment-runs/{run!.CoursePaymentRunId}")).StatusCode);
    }

    /// <summary>Erlaubt den Export aller Kontaktfelder ausschließlich mit dem Kontaktleserecht.</summary>
    [Fact]
    public async Task ContactExportRequiresContactsReadAndIncludesAreaFields()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/contacts/export")).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", "contacts.read"))).Succeeded);
        }
        var response = await client.GetAsync("/api/contacts/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("ContactId,ContactType,FirstName,LastName,CompanyName,Email,Phone,Address,Notes,MemberId",
            await response.Content.ReadAsStringAsync());
    }

    /// <summary>Schützt den Mitgliederexport und prüft, dass die Import-Endpunkte entfernt sind.</summary>
    [Fact]
    public async Task MemberExportRequiresReadPermissionAndImportRoutesAreRemoved()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var export = new MemberExportRequest(new MemberListQuery(), [Guid.NewGuid()], ["firstName"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/members/export", export)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", "members.read"))).Succeeded);
        }
        var exported = await client.PostAsJsonAsync("/api/members/export", export);
        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
        Assert.Equal("no-store", exported.Headers.CacheControl?.ToString());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", "members.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/imports/members/columns", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/imports/members/preview", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/imports/members/import", null)).StatusCode);
    }

    /// <summary>Verweigert Prüfung und Download der BLSV-Bestandserhebung ohne Mitgliederleserecht und liefert mit ihm die Vorabprüfung.</summary>
    [Fact]
    public async Task BlsvExportRequiresMemberReadPermission()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/members/export/blsv")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/members/export/blsv", null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", "members.read"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/members/export/blsv")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/members/export/blsv", null)).StatusCode);
    }

    /// <summary>Prüft vollständige Leserechte, XML-Download und inhaltsfreie Protokollierung über die HTTP-Pipeline.</summary>
    [Fact]
    public async Task MemberXmlExportRequiresCompleteReadPermissionsAndLogsAudit()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        var memberId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var administrator = await db.Users.SingleAsync(user => user.Id == administratorId);
            db.Members.Add(new Member
            {
                MemberId = memberId,
                OrganizationId = administrator.OrganizationId,
                MemberType = "Person",
                FirstName = "Ada & Co",
                LastName = "Lovelace",
                Status = "Active"
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var request = new MemberXmlExportRequest(new MemberListQuery(), [memberId], true);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/members/export/xml", request)).StatusCode);
        await AddPermissionAsync(factory, administratorId, "members.read");
        var blocked = await client.PostAsJsonAsync("/api/members/export/xml", request);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        var blockedText = await blocked.Content.ReadAsStringAsync();
        Assert.Contains("contacts.read", blockedText);
        Assert.Contains("finance.read", blockedText);
        Assert.Contains("administration.read", blockedText);
        foreach (var permission in new[] { "contacts.read", "finance.read", "administration.read" })
            await AddPermissionAsync(factory, administratorId, permission);
        var exported = await client.PostAsJsonAsync("/api/members/export/xml", request);
        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
        Assert.Equal("no-store", exported.Headers.CacheControl?.ToString());
        Assert.StartsWith("application/xml", exported.Content.Headers.ContentType?.ToString());
        Assert.Equal("mitglieder.xml", exported.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var xml = await exported.Content.ReadAsStringAsync();
        Assert.Contains("<MembersExport formatVersion=\"1\"", xml);
        Assert.Contains("Ada &amp; Co", xml);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var audit = await db.AuditEntries.SingleAsync(entry => entry.Action == "MemberXmlExported");
            Assert.Equal(administratorId, audit.AdministratorId);
            Assert.Equal("MemberExport", audit.EntityType);
            Assert.DoesNotContain("Ada", audit.ChangeSummary);
            Assert.DoesNotContain("Lovelace", audit.ChangeSummary);
        }
    }

    /// <summary>Prüft Mitgliederlese- und -schreibrechte für die Gruppenübersicht im Hauptbereich.</summary>
    [Fact]
    public async Task MemberGroupsRequireMembersReadAndWritePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        var memberId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var administrator = await db.Users.SingleAsync(user => user.Id == administratorId);
            db.Members.Add(new Member
            {
                MemberId = memberId, OrganizationId = administrator.OrganizationId, MemberType = "Person",
                FirstName = "Ada", LastName = "Lovelace", MemberNumber = 1,
                EntryDate = new DateOnly(2020, 1, 1), Status = "Active"
            });
            db.Groups.Add(new Group
            {
                GroupId = groupId, OrganizationId = administrator.OrganizationId, Name = "Jugend"
            });
            await db.SaveChangesAsync();
            await MainGroupService.SynchronizeAsync(
                db, administrator.OrganizationId, memberId, new DateOnly(2020, 1, 1), null, CancellationToken.None);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/member-groups")).StatusCode);
        await AddPermissionAsync(factory, administratorId, "members.read");
        var overview = await client.GetAsync("/api/member-groups");
        Assert.Equal(HttpStatusCode.OK, overview.StatusCode);
        var groups = await overview.Content.ReadFromJsonAsync<List<MemberGroupSummaryResponse>>();
        var group = Assert.Single(groups!, item => item.GroupId == groupId);
        Assert.Equal(0, group.MemberCount);
        var request = new GroupMemberAssignmentRequest(memberId, new DateOnly(2024, 1, 1));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync($"/api/member-groups/{groupId}/members", request)).StatusCode);
        await AddPermissionAsync(factory, administratorId, "members.write");
        var assigned = await client.PostAsJsonAsync($"/api/member-groups/{groupId}/members", request);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var members = await client.GetFromJsonAsync<List<GroupMemberResponse>>($"/api/member-groups/{groupId}/members");
        var member = Assert.Single(members!);
        Assert.Equal("Ada Lovelace", member.PersonName);
        Assert.Equal(1, member.MemberNumber);
    }

    /// <summary>Prüft Rechte, Bestätigung, Organisationsgrenze und die Löschfolgen für Direkt- und Gruppenchats über HTTP und SQLite.</summary>
    [Fact]
    public async Task ChatRoomsCanBeDeletedAfterConfirmationWithMembershipsAndMessages()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Foreign Keys=True;Pooling=False";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var factory = new TestApplication(connectionString);
        using var client = CreateClient(factory);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<WeVereinDbContext>().Database.EnsureCreatedAsync();

        var administratorId = await SeedAdministratorAsync(factory);
        var directId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        var foreignId = Guid.NewGuid();
        var foreignOrganizationId = Guid.NewGuid();
        Guid organizationId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            organizationId = (await db.Users.SingleAsync(user => user.Id == administratorId)).OrganizationId;
            db.Organizations.Add(new Organization { OrganizationId = foreignOrganizationId, Name = "Anderer Verein" });
            foreach (var (roomId, ownerId, type) in new[] { (directId, organizationId, "Direct"), (groupId, organizationId, "Group"), (foreignId, foreignOrganizationId, "Group") })
            {
                db.ChatRooms.Add(new ChatRoom { ChatRoomId = roomId, OrganizationId = ownerId, Name = type == "Direct" ? "" : "Gruppe", RoomType = type, PostingPolicy = "AllMembers" });
                for (var number = 1; number <= (type == "Direct" ? 2 : 1); number++)
                {
                    var memberId = Guid.NewGuid();
                    db.Members.Add(new Member
                    {
                        MemberId = memberId, OrganizationId = ownerId, MemberType = "Person",
                        FirstName = "Test", LastName = $"{type}-{number}", MemberNumber = type == "Direct" ? number : 3,
                        EntryDate = new DateOnly(2020, 1, 1), Status = "Active"
                    });
                    db.ChatMemberships.Add(new ChatMembership { OrganizationId = ownerId, ChatRoomId = roomId, MemberId = memberId, Role = "Member", JoinedAt = DateTimeOffset.UtcNow });
                    db.ChatMessages.Add(new ChatMessage { ChatMessageId = Guid.NewGuid(), OrganizationId = ownerId, ChatRoomId = roomId, SenderId = memberId, Body = "Testnachricht", SentAt = DateTimeOffset.UtcNow });
                }
            }
            await db.SaveChangesAsync();
        }

        await AddPermissionAsync(factory, administratorId, "members.read");
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/chat-rooms")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/chat-rooms/{directId}?confirmed=true")).StatusCode);

        await AddPermissionAsync(factory, administratorId, "members.write");
        var rooms = await client.GetFromJsonAsync<List<ChatRoomResponse>>("/api/chat-rooms");
        Assert.Equal(new[] { directId, groupId }.Order(), rooms!.Select(room => room.ChatRoomId).Order());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/chat-rooms/{directId}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync($"/api/chat-rooms/{directId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync($"/api/chat-rooms/{groupId}?confirmed=false")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/chat-rooms/{foreignId}?confirmed=true")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/chat-rooms/{directId}?confirmed=true")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/chat-rooms/{groupId}?confirmed=true")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/chat-rooms/{directId}?confirmed=true")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<List<ChatRoomResponse>>("/api/chat-rooms"))!);

        await using var verificationScope = factory.Services.CreateAsyncScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
        Assert.Equal(foreignId, (await verificationDb.ChatRooms.SingleAsync()).ChatRoomId);
        Assert.Equal(foreignId, (await verificationDb.ChatMemberships.SingleAsync()).ChatRoomId);
        Assert.Equal(foreignId, (await verificationDb.ChatMessages.SingleAsync()).ChatRoomId);
        var audits = await verificationDb.AuditEntries.Where(entry => entry.Action == "ChatRoomDeleted").ToListAsync();
        Assert.Equal(new[] { directId, groupId }.Order(), audits.Select(entry => entry.EntityId).Order());
        Assert.All(audits, entry => Assert.Equal((organizationId, (Guid?)administratorId), (entry.OrganizationId, entry.AdministratorId)));
    }

    /// <summary>Verlangt für die Familiengruppen-Auswertung beide Leserechte und weist Nicht-Familienbeiträge ab.</summary>
    [Fact]
    public async Task FamilyGroupEvaluationRequiresBothReadPermissionsAndRejectsNonFamilyContributions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        var familyId = Guid.NewGuid();
        var normalId = Guid.NewGuid();
        var foreignId = Guid.NewGuid();
        var foreignOrganizationId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var organizationId = await db.Users.Where(user => user.Id == administratorId)
                .Select(user => user.OrganizationId).SingleAsync();
            db.Organizations.Add(new Organization
            {
                OrganizationId = foreignOrganizationId, Name = "Fremdverein", CreatedAt = DateTimeOffset.UtcNow
            });
            db.ContributionGroups.AddRange(
                new ContributionGroup
                {
                    ContributionGroupId = familyId, OrganizationId = organizationId, Name = "Familienbeitrag",
                    AnnualAmount = 100m, Currency = "EUR", EntryRule = "FullYear", IsActive = true,
                    Scope = "Main", IsFamilyContribution = true, MaxAdults = 2
                },
                new ContributionGroup
                {
                    ContributionGroupId = normalId, OrganizationId = organizationId, Name = "Normaltarif",
                    AnnualAmount = 70m, Currency = "EUR", EntryRule = "FullYear", IsActive = true,
                    Scope = "Main", IsFamilyContribution = false
                },
                new ContributionGroup
                {
                    ContributionGroupId = foreignId, OrganizationId = foreignOrganizationId, Name = "Fremder Familienbeitrag",
                    AnnualAmount = 100m, Currency = "EUR", EntryRule = "FullYear", IsActive = true,
                    Scope = "Main", IsFamilyContribution = true
                });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var url = $"/api/contributions/groups/{familyId}/family-groups";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        await AddPermissionAsync(factory, administratorId, "administration.read");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        await AddPermissionAsync(factory, administratorId, "members.read");
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var evaluation = await response.Content.ReadFromJsonAsync<FamilyGroupEvaluationResponse>();
        Assert.Equal(familyId, evaluation!.ContributionGroupId);
        Assert.True(evaluation.IsFamilyContribution);
        Assert.Equal(2, evaluation.MaxAdults);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            var adminReadClaim = (await userManager.GetClaimsAsync(administrator!))
                .Single(claim => claim.Type == "permission" && claim.Value == "administration.read");
            Assert.True((await userManager.RemoveClaimAsync(administrator!, adminReadClaim)).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        await AddPermissionAsync(factory, administratorId, "administration.read");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(
            $"/api/contributions/groups/{normalId}/family-groups")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(
            $"/api/contributions/groups/{Guid.NewGuid()}/family-groups")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(
            $"/api/contributions/groups/{foreignId}/family-groups")).StatusCode);
    }

    /// <summary>Ergänzt eine Berechtigung für ein vorhandenes Administrationskonto im Testhost.</summary>
    private static async Task AddPermissionAsync(TestApplication factory, Guid administratorId, string permission)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
        var administrator = await manager.FindByIdAsync(administratorId.ToString());
        Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", permission))).Succeeded);
    }

    /// <summary>Prüft, dass Testdaten-Endpunkte ohne ausdrückliche Aktivierung nicht verfügbar sind.</summary>
    [Fact]
    public async Task TestDataEndpointsAreUnavailableWhenDisabled()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/testdata/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/testdata/member-invitation?email=mitglied%40example.invalid")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/testdata/reset", null)).StatusCode);
    }

    /// <summary>Prüft die Sitzungswiederherstellung und den Schutz nach der Abmeldung.</summary>
    [Fact]
    public async Task LoginRestoresSessionAndLogoutRevokesAccess()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        await SeedAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var session = await client.GetFromJsonAsync<AdministratorSessionResponse>("/api/auth/session");
        Assert.Equal(Email, session!.Email);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/members")).StatusCode);
    }

    /// <summary>Prüft, dass falsche Zugangsdaten keine Sitzung erzeugen.</summary>
    [Fact]
    public async Task InvalidCredentialsDoNotCreateSession()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        await SeedAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, "wrong-password")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
    }

    /// <summary>Prüft, dass eine Deaktivierung unmittelbar auch bestehende Sitzungen sperrt.</summary>
    [Fact]
    public async Task DisabledAdministratorCannotUseExistingSessionOrSignIn()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var administrator = await db.Users.SingleAsync(user => user.Id == administratorId);
            administrator.Status = "Inactive";
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
    }

    /// <summary>Prüft, dass ein gelöschtes Administrationskonto seine Sitzung verliert, nicht mehr erscheint und sich nicht mehr anmeldet.</summary>
    [Fact]
    public async Task DeletedAdministratorCannotUseExistingSessionOrSignIn()
    {
        await using var factory = new TestApplication();
        var actorId = await SeedAdministratorAsync(factory);
        var targetId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var actor = await db.Users.SingleAsync(user => user.Id == actorId);
            Assert.True((await userManager.AddClaimAsync(actor, new Claim("permission", "administration.read"))).Succeeded);
            Assert.True((await userManager.AddClaimAsync(actor, new Claim("permission", "administration.write"))).Succeeded);
            var target = new Administrator
            {
                Id = targetId,
                OrganizationId = actor.OrganizationId,
                Email = "target@example.invalid",
                UserName = "target@example.invalid",
                EmailConfirmed = true
            };
            var result = await userManager.CreateAsync(target, Password);
            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        }

        using var targetClient = CreateClient(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await targetClient.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest("target@example.invalid", Password, false))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await targetClient.GetAsync("/api/auth/session")).StatusCode);

        using var adminClient = CreateClient(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(adminClient, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.DeleteAsync($"/api/administrators/{actorId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.DeleteAsync($"/api/administrators/{targetId}")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await targetClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await targetClient.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest("target@example.invalid", Password, false))).StatusCode);
        var accounts = await adminClient.GetFromJsonAsync<AdministratorResponse[]>("/api/administrators");
        Assert.DoesNotContain(accounts!, account => account.AdministratorId == targetId);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PatchAsJsonAsync(
            $"/api/administrators/{targetId}", new AdministratorUpdateRequest { FirstName = "Neu" })).StatusCode);
    }

    /// <summary>Prüft aktuelle direkte und rollenbasierte Rechte in einer bereits bestehenden Sitzung.</summary>
    [Fact]
    public async Task ExistingSessionUsesCurrentDirectAndRolePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "members.read"))).Succeeded);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/events")).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.RemoveClaimAsync(administrator!, new Claim("permission", "members.read"))).Succeeded);
            var role = new OrganizationRole
            {
                RoleId = Guid.NewGuid(),
                OrganizationId = administrator!.OrganizationId,
                Name = "Termine",
                Permissions = JsonSerializer.Serialize(new[] { "meetings.read" })
            };
            db.OrganizationRoles.Add(role);
            db.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
            {
                OrganizationId = administrator.OrganizationId,
                AdministratorId = administrator.Id,
                RoleId = role.RoleId
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/members")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/events")).StatusCode);
        var session = await client.GetFromJsonAsync<AdministratorSessionResponse>("/api/auth/session");
        Assert.DoesNotContain("members.read", session!.Permissions);
        Assert.Contains("meetings.read", session.Permissions);
    }

    /// <summary>Prüft das separate Rollenverwaltungsrecht und die Grenze eigener Rechte über HTTP.</summary>
    [Fact]
    public async Task RoleCreationRequiresRoleManagementAndOwnedPermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            foreach (var permission in new[] { "administration.read", "administration.write" })
                Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", permission))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var request = new RoleRequest("Mitglieder", ["members.read"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/roles", request)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", "roles.manage"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/roles", request)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await manager.FindByIdAsync(administratorId.ToString());
            Assert.True((await manager.AddClaimAsync(administrator!, new Claim("permission", "members.read"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/roles", request)).StatusCode);
    }

    /// <summary>Prüft die getrennten Lese- und Schreibberechtigungen für Termine.</summary>
    [Fact]
    public async Task EventAccessRequiresReadAndWritePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/events")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "meetings.read"))).Succeeded);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/events")).StatusCode);
        var unknownEventId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/events/{unknownEventId}/invitation-preview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/events/{unknownEventId}/invitations",
            new EventInvitationRequest { Confirmed = true })).StatusCode);
        var request = new EventRequest("Vereinstermin", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/events", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/events/{Guid.NewGuid()}", request)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "meetings.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/events", request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/events/{unknownEventId}/invitations",
            new EventInvitationRequest { Confirmed = true })).StatusCode);
    }

    /// <summary>Prüft die getrennten Lese- und Schreibberechtigungen für Aufgaben.</summary>
    [Fact]
    public async Task TaskAccessRequiresReadAndWritePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "tasks.read"))).Succeeded);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/tasks/options")).StatusCode);
        var request = new TaskRequest { Title = "Aufgabe über HTTP" };
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/tasks", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PatchAsJsonAsync($"/api/tasks/{Guid.NewGuid()}", new UpdateTaskRequest { Status = "Done" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.DeleteAsync($"/api/tasks/{Guid.NewGuid()}?confirmed=true")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "tasks.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var created = await client.PostAsJsonAsync("/api/tasks", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var task = await created.Content.ReadFromJsonAsync<TaskResponse>();
        Assert.Equal("Aufgabe über HTTP", task!.Title);
        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync($"/api/tasks/{task.TaskId}/comments",
                new TaskCommentRequest { Body = "Erster Kommentar" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PatchAsJsonAsync($"/api/tasks/{task.TaskId}", new UpdateTaskRequest { Status = "Done" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync($"/api/tasks/{task.TaskId}?confirmed=true")).StatusCode);
    }

    /// <summary>Prüft die getrennten Lese- und Schreibberechtigungen für die Dateiverwaltung.</summary>
    [Fact]
    public async Task FileAccessRequiresReadAndWritePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/files")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "files.read"))).Succeeded);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/files")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/files/folders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/files/batch-delete", new FileSelectionRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/member-access/files")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/files/folders", new FileFolderRequest { Name = "Protokolle" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/public/files/{Guid.NewGuid()}/download")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "files.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync("/api/files/folders", new FileFolderRequest { Name = "Protokolle" })).StatusCode);
        using var image = new ByteArrayContent([1, 2, 3]);
        image.Headers.ContentType = new("image/png");
        using var html = new StringContent("<script></script>", System.Text.Encoding.UTF8, "text/html");
        using var imageForm = new MultipartFormDataContent { { image, "File", "bild.png" } };
        using var htmlForm = new MultipartFormDataContent { { html, "File", "seite.html" } };
        var imageFile = await (await client.PostAsync("/api/files", imageForm)).Content.ReadFromJsonAsync<FileEntryResponse>();
        var htmlFile = await (await client.PostAsync("/api/files", htmlForm)).Content.ReadFromJsonAsync<FileEntryResponse>();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync($"/api/files/{imageFile!.FileEntryId}")).StatusCode);
        var viewed = await client.GetAsync($"/api/files/{imageFile.FileEntryId}/download?view=true");
        Assert.Equal("inline", viewed.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("nosniff", viewed.Headers.GetValues("X-Content-Type-Options").Single());
        var linked = await (await client.PostAsJsonAsync($"/api/files/{htmlFile!.FileEntryId}/public-link",
            new PublicLinkRequest { Confirmed = true })).Content.ReadFromJsonAsync<FileEntryResponse>();
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        var published = await client.GetAsync(linked!.PublicUrl);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal("attachment", published.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("noindex", published.Headers.GetValues("X-Robots-Tag").Single());
    }

    /// <summary>Prüft Modulberechtigungen und die Trennung von Mitgliedsdaten verschiedener Organisationen.</summary>
    [Fact]
    public async Task MemberAccessRequiresPermissionAndRemainsOrganizationScoped()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/members")).StatusCode);

        var ownMemberId = Guid.NewGuid();
        var foreignMemberId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await db.Users.SingleAsync(user => user.Id == administratorId);
            var foreignOrganization = new Organization { OrganizationId = Guid.NewGuid(), Name = "Fremder Verein" };
            db.Organizations.Add(foreignOrganization);
            db.Members.AddRange(
                new Member { MemberId = ownMemberId, OrganizationId = administrator.OrganizationId, MemberType = "Person", Status = "Active", FirstName = "Eigen" },
                new Member { MemberId = foreignMemberId, OrganizationId = foreignOrganization.OrganizationId, MemberType = "Person", Status = "Active", FirstName = "Fremd" });
            await db.SaveChangesAsync();
            Assert.True((await userManager.AddClaimAsync(administrator, new Claim("permission", "members.read"))).Succeeded);
        }

        // Identity claims are included when the next session is issued.
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        var members = await client.GetFromJsonAsync<MemberListResponse>("/api/members");
        Assert.Single(members!.Items);
        Assert.Equal("Eigen", members.Items[0].FirstName);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/members/{ownMemberId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/members/{foreignMemberId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(
            $"/api/members/{ownMemberId}",
            new MemberProfileRequest { FirstName = "Nicht erlaubt" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(
            "/api/members/bulk-exit",
            new BulkMemberExitRequest([ownMemberId], new DateOnly(2025, 6, 30)))).StatusCode);
    }

    /// <summary>Prüft, dass Massen-Einladungen sowohl Mitglieder- als auch Administrationsschreibrecht erfordern.</summary>
    [Fact]
    public async Task MemberInvitationBatchesRequireBothWritePermissions()
    {
        await using var factory = new TestApplication();
        using var client = CreateClient(factory);
        var administratorId = await SeedAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/member-access/invitation-batches")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "members.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/member-access/invitation-batches")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/member-access/invitations/preview",
            new MemberInvitationSelectionRequest(new MemberListQuery(), null))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
            var administrator = await userManager.FindByIdAsync(administratorId.ToString());
            Assert.True((await userManager.AddClaimAsync(administrator!, new Claim("permission", "administration.write"))).Succeeded);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(client, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/member-access/invitation-batches")).StatusCode);
        var invalidPreview = await client.PostAsJsonAsync("/api/member-access/invitations/preview",
            new MemberInvitationSelectionRequest(new MemberListQuery(), null));
        Assert.Equal(HttpStatusCode.BadRequest, invalidPreview.StatusCode);
    }

    /// <summary>Erstellt ein aktives Administrationskonto in der isolierten Testdatenbank.</summary>
    private static async Task<Guid> SeedAdministratorAsync(TestApplication factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
        var organization = new Organization { OrganizationId = Guid.NewGuid(), Name = "Testverein" };
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        var administrator = new Administrator
        {
            Id = Guid.NewGuid(),
            OrganizationId = organization.OrganizationId,
            Email = Email,
            UserName = Email,
            EmailConfirmed = true
        };
        var result = await userManager.CreateAsync(administrator, Password);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        return administrator.Id;
    }

    /// <summary>Sendet eine Anmeldung mit den angegebenen Zugangsdaten.</summary>
    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, password, false));

    /// <summary>Sendet Bilddaten als Logo-Upload an die organisationsgebundene API.</summary>
    private static async Task<HttpResponseMessage> UploadLogoAsync(HttpClient client, byte[] imageData)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(imageData);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "logo", "logo.png");
        return await client.PutAsync("/api/organization/logo", content);
    }

    /// <summary>Erzeugt ein kleines PNG-Testbild mit kontrollierbarer Breite und Pixelfarbe.</summary>
    private static Task<byte[]> CreatePngAsync(int width = 1, int height = 1, byte red = 40)
        => CreateImageAsync(SKEncodedImageFormat.Png, width, height, red);

    /// <summary>Erzeugt ein Testbild im angegebenen Format und mit kontrollierbarer Breite.</summary>
    private static Task<byte[]> CreateImageAsync(
        SKEncodedImageFormat format, int width = 1, int height = 1, byte red = 40)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.SetPixel(0, 0, new SKColor(red, 70, 120, 255));
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, 100);
        return Task.FromResult(encoded.ToArray());
    }

    /// <summary>Erstellt einen HTTPS-Testclient, der sichere Sitzungscookies mitsendet.</summary>
    private static HttpClient CreateClient(TestApplication factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    /// <summary>Startet die echte HTTP-Pipeline mit einer isolierten Testdatenbank.</summary>
    private sealed class TestApplication(string? sqliteConnectionString = null) : WebApplicationFactory<Program>
    {
        private readonly string databaseName = Guid.NewGuid().ToString();

        /// <summary>Ersetzt die Produktionsdatenbank und deaktiviert Migrationen und Bootstrap im Testhost.</summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Database"] = "Data Source=:memory:",
                    ["Database:ApplyMigrationsOnStartup"] = "false",
                    ["Bootstrap:OrganizationName"] = "",
                    ["Bootstrap:AdministratorEmail"] = "",
                    ["Bootstrap:AdministratorPassword"] = ""
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<WeVereinDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<WeVereinDbContext>>();
                services.AddDbContext<WeVereinDbContext>(options =>
                {
                    if (sqliteConnectionString is null) options.UseInMemoryDatabase(databaseName);
                    else options.UseSqlite(sqliteConnectionString);
                });
                services.RemoveAll<IMemberInvitationSender>();
                services.AddSingleton<TestInvitationSender>();
                services.AddSingleton<IMemberInvitationSender>(provider => provider.GetRequiredService<TestInvitationSender>());
            });
        }
    }

    /// <summary>Erfasst Testeinladungen, ohne Nachrichten an externe Systeme zu versenden.</summary>
    private sealed class TestInvitationSender : IMemberInvitationSender
    {
        public string? Email { get; private set; }
        public string? Token { get; private set; }

        /// <summary>Merkt Empfänger und Token ausschließlich im isolierten Testhost.</summary>
        public Task SendAsync(Guid organizationId, string email, string token, CancellationToken cancellationToken)
        {
            Email = email;
            Token = token;
            return Task.CompletedTask;
        }
    }
}
