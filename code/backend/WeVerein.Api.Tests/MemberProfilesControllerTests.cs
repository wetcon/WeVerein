using System.Security.Claims;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Controllers;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Pflichtdaten, Laufzeiten, Validierung und Auditverhalten der Mitgliederprofile.</summary>
public sealed class MemberProfilesControllerTests
{
    /// <summary>Schließt einen Altnummernkonflikt nur nach expliziter Prüfung des erhaltenen Freifelds.</summary>
    [Fact]
    public async Task OldNumberConflictRequiresExplicitConfirmation()
    {
        var (controller, db) = CreateController();
        await using var disposableDb = db;
        var created = Assert.IsType<MemberProfileResponse>(Assert.IsType<CreatedAtActionResult>((await controller.CreateMember(
            new MemberProfileRequest { MemberType = "Company", CompanyName = "Verein", Address = ValidAddress(), Status = "Active" },
            default)).Result).Value);
        var org = (await db.Organizations.SingleAsync()).OrganizationId;
        var field = new CustomFieldDefinition { CustomFieldId = Guid.NewGuid(), OrganizationId = org,
            EntityType = "Member", Label = "Alte Mitgliedsnummer", FieldType = "Text" };
        var issue = new DataQualityIssue { DataQualityIssueId = Guid.NewGuid(), OrganizationId = org, EntityType = "Member",
            EntityId = created.MemberId, Code = "DfbNetOldNumberConflict", Description = "Bitte prüfen.", DetectedAt = DateTimeOffset.UtcNow };
        db.CustomFieldDefinitions.Add(field);
        db.DataQualityIssues.Add(issue);
        await db.SaveChangesAsync();
        var values = new Dictionary<Guid, string?> { [field.CustomFieldId] = "alt" };
        await controller.UpdateMember(created.MemberId, new MemberProfileRequest { CustomFieldValues = values }, default);
        Assert.False(issue.IsResolved);
        var result = await controller.UpdateMember(created.MemberId, new MemberProfileRequest
        {
            CustomFieldValues = values, ResolveOldNumberConflict = true
        }, default);
        Assert.IsType<OkObjectResult>(result.Result);
        Assert.True(issue.IsResolved);
    }

    /// <summary>Vergibt auch bei paralleler Profilanlage eindeutige Nummern je Verein und verwendet gelöschte Nummern nicht erneut.</summary>
    [Fact]
    public async Task MemberNumbersAreConcurrentOrganizationScopedAndNeverReused()
    {
        var path = Path.Combine(Path.GetTempPath(), $"weverein-member-numbers-{Guid.NewGuid():N}.db");
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        var options = new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connectionString).Options;
        var org = Guid.NewGuid(); var otherOrg = Guid.NewGuid(); var actor = Guid.NewGuid(); var otherActor = Guid.NewGuid();
        try
        {
            await using (var setup = new WeVereinDbContext(options))
            {
                await setup.Database.MigrateAsync();
                setup.Organizations.AddRange(
                    new Organization { OrganizationId = org, Name = "A", Settings = """{"allowOrganizationMembers":true}""" },
                    new Organization { OrganizationId = otherOrg, Name = "B", Settings = """{"allowOrganizationMembers":true}""" });
                setup.Users.AddRange(new Administrator { Id = actor, OrganizationId = org, UserName = "a" },
                    new Administrator { Id = otherActor, OrganizationId = otherOrg, UserName = "b" });
                await setup.SaveChangesAsync();
            }

            /// <summary>Legt ein Profil über einen unabhängigen Kontext mit den jeweiligen Vereinsrechten an.</summary>
            async Task<MemberProfileResponse> CreateAsync(Guid scope, Guid user, int index)
            {
                await using var db = new WeVereinDbContext(options);
                var identity = new ClaimsIdentity([
                    new Claim("organization_id", scope.ToString()), new Claim(ClaimTypes.NameIdentifier, user.ToString())
                ], "test");
                var controller = new MemberProfilesController(db)
                {
                    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
                };
                var result = await controller.CreateMember(new MemberProfileRequest
                {
                    MemberType = "Company", CompanyName = $"Firma {index}", Address = ValidAddress(), Status = "Active"
                }, default);
                return Assert.IsType<MemberProfileResponse>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
            }

            var created = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => CreateAsync(org, actor, index)));
            Assert.Equal(Enumerable.Range(1, 8).Select(value => (long?)value), created.Select(item => item.MemberNumber).Order());
            Assert.Equal(1, (await CreateAsync(otherOrg, otherActor, 0)).MemberNumber);
            await using (var cleanup = new WeVereinDbContext(options))
            {
                cleanup.Members.Remove(await cleanup.Members.SingleAsync(item => item.MemberId == created[0].MemberId));
                await cleanup.SaveChangesAsync();
            }
            Assert.Equal(9, (await CreateAsync(org, actor, 9)).MemberNumber);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    /// <summary>Prüft, dass Personenprofile Vor- und Nachnamen benötigen.</summary>
    [Fact]
    public async Task PersonProfileRequiresFirstAndLastName()
    {
        var (controller, _) = CreateController();

        var result = await controller.CreateMember(
            new MemberProfileRequest { MemberType = "Person", Status = "Active" },
            CancellationToken.None);

        var errors = ReadValidationErrors(result.Result);
        Assert.Contains(nameof(MemberProfileRequest.FirstName), errors.Keys);
        Assert.Contains(nameof(MemberProfileRequest.LastName), errors.Keys);
    }

    /// <summary>Prüft, dass Firmenprofile einen Firmennamen benötigen.</summary>
    [Fact]
    public async Task CompanyProfileRequiresCompanyName()
    {
        var (controller, _) = CreateController();

        var result = await controller.CreateMember(
            new MemberProfileRequest { MemberType = "Company", Status = "Active" },
            CancellationToken.None);

        Assert.Contains(nameof(MemberProfileRequest.CompanyName), ReadValidationErrors(result.Result).Keys);
    }

    /// <summary>Prüft, dass die Mitgliedstyp-Optionen die Freigabe der Organisation widerspiegeln.</summary>
    [Fact]
    public async Task MemberOptionsReflectOrganizationSetting()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        var enabled = Assert.IsType<MemberOptionsResponse>(Assert.IsType<OkObjectResult>((await controller.GetOptions(default)).Result).Value);
        Assert.True(enabled.AllowOrganizationMembers);

        (await dbContext.Organizations.SingleAsync()).Settings = "{}";
        await dbContext.SaveChangesAsync();

        var disabled = Assert.IsType<MemberOptionsResponse>(Assert.IsType<OkObjectResult>((await controller.GetOptions(default)).Result).Value);
        Assert.False(disabled.AllowOrganizationMembers);
    }

    /// <summary>Verweigert die Anlage eines Organisationsprofils ohne Freigabe in den Vereinsdaten.</summary>
    [Fact]
    public async Task CompanyProfileRequiresOrganizationSetting()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        (await dbContext.Organizations.SingleAsync()).Settings = "{}";
        await dbContext.SaveChangesAsync();

        var result = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Company", CompanyName = "Verein", Address = ValidAddress(), Status = "Active"
            },
            CancellationToken.None);

        Assert.Contains(nameof(MemberProfileRequest.MemberType), ReadValidationErrors(result.Result).Keys);
    }

    /// <summary>Erlaubt die Pflege eines bestehenden Organisationsprofils auch nach dem Ausschalten der Freigabe.</summary>
    [Fact]
    public async Task ExistingCompanyProfileRemainsEditableAfterSettingIsDisabled()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        var created = Assert.IsType<MemberProfileResponse>(Assert.IsType<CreatedAtActionResult>((await controller.CreateMember(
            new MemberProfileRequest { MemberType = "Company", CompanyName = "Verein", Address = ValidAddress(), Status = "Active" },
            CancellationToken.None)).Result).Value);
        (await dbContext.Organizations.SingleAsync()).Settings = "{}";
        await dbContext.SaveChangesAsync();

        var updated = await controller.UpdateMember(
            created.MemberId, new MemberProfileRequest { CompanyName = "Neuer Vereinsname" }, CancellationToken.None);

        var saved = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>(updated.Result).Value);
        Assert.Equal("Neuer Vereinsname", saved.CompanyName);
    }

    /// <summary>Prüft, dass ein angegebenes Geburtsdatum für Personenprofile verpflichtend ist.</summary>
    [Fact]
    public async Task PersonProfileRequiresBirthDate()
    {
        var (controller, _) = CreateController();

        var result = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                Address = ValidAddress(),
                Status = "Active"
            },
            CancellationToken.None);

        Assert.Contains(nameof(MemberProfileRequest.BirthDate), ReadValidationErrors(result.Result).Keys);
    }

    /// <summary>Prüft, dass Straßenname, Ort und Postleitzahl für jede Adresse erforderlich sind.</summary>
    [Fact]
    public async Task EveryProfileRequiresCompleteAddress()
    {
        var (controller, _) = CreateController();

        var result = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Company",
                CompanyName = "Analytical Engines GmbH",
                Address = new MemberAddressRequest(),
                Status = "Active"
            },
            CancellationToken.None);

        var errors = ReadValidationErrors(result.Result);
        Assert.Contains("Address.Street", errors.Keys);
        Assert.Contains("Address.City", errors.Keys);
        Assert.Contains("Address.PostalCode", errors.Keys);
    }

    /// <summary>Prüft, dass ungültige E-Mail-Adressen abgewiesen werden.</summary>
    [Fact]
    public async Task ProfileRejectsInvalidPrimaryEmail()
    {
        var (controller, _) = CreateController();

        var result = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                PrimaryEmail = "not-an-email",
                Status = "Active"
            },
            CancellationToken.None);

        Assert.Contains(nameof(MemberProfileRequest.PrimaryEmail), ReadValidationErrors(result.Result).Keys);
    }

    /// <summary>Prüft das Speichern von Geburtsdatum, Adresse und mehreren Mitgliedschaftszeiträumen.</summary>
    [Fact]
    public async Task ProfileStoresMultipleMembershipTerms()
    {
        var (controller, dbContext) = CreateController();

        var result = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                Status = "Active",
                Memberships =
                [
                    new MembershipRequest(new DateOnly(2024, 1, 1), new DateOnly(2024, 12, 31), "Ended", [], null),
                    new MembershipRequest(new DateOnly(2025, 1, 1), null, "Active", [], null)
                ]
            },
            CancellationToken.None);

        var profile = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<CreatedAtActionResult>(result.Result).Value);
        Assert.Equal(1, profile.MemberNumber);
        Assert.Equal(2, profile.Memberships.Count);
        Assert.Equal(new DateOnly(1990, 1, 1), profile.BirthDate);
        Assert.Equal("1 Main Street", profile.Address?.Street);
        Assert.Equal("London", profile.Address?.City);
        Assert.Equal("SW1A 1AA", profile.Address?.PostalCode);
        Assert.Equal(2, await dbContext.Memberships.CountAsync());
    }

    /// <summary>Prüft, dass Katalog-Ehrungen mit Verleihdatum im Mitgliederprofil angezeigt werden.</summary>
    [Fact]
    public async Task ProfileReturnsAssignedCatalogHonors()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;

        var createResult = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                Status = "Active"
            },
            CancellationToken.None);
        var created = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<CreatedAtActionResult>(createResult.Result).Value);
        var organizationId = created.MemberId == Guid.Empty ? Guid.Empty : (await dbContext.Members.SingleAsync()).OrganizationId;
        var honor = new Honor
        {
            HonorId = Guid.NewGuid(), OrganizationId = organizationId, Name = "Ehrenmitglied",
            Description = "Langjährige Verdienste", FeeExemptionScope = "Main"
        };
        dbContext.Honors.Add(honor);
        dbContext.MemberHonors.Add(new MemberHonor
        {
            MemberHonorId = Guid.NewGuid(), OrganizationId = organizationId, MemberId = created.MemberId,
            HonorId = honor.HonorId, AwardedAt = new DateOnly(2024, 5, 1), Comment = "Interne Notiz zur Verleihung"
        });
        await dbContext.SaveChangesAsync();

        var result = await controller.GetMember(created.MemberId, CancellationToken.None);
        var profile = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        var assigned = Assert.Single(profile.Honors);
        Assert.Equal("Ehrenmitglied", assigned.Name);
        Assert.Equal("Langjährige Verdienste", assigned.Description);
        Assert.Equal(new DateOnly(2024, 5, 1), assigned.AwardedAt);
        Assert.Equal("Interne Notiz zur Verleihung", assigned.Comment);
        Assert.Equal("Main", assigned.FeeExemptionScope);
    }

    /// <summary>Prüft, dass neue Mitgliedschaftszeiträume die bereits gespeicherte Historie ergänzen.</summary>
    /// <summary>Prüft, dass beim Ergänzen einer Mitgliedschaft frühere Zeiträume erhalten bleiben.</summary>
    [Fact]
    public async Task UpdatingProfileAddsMembershipWithoutDeletingHistoricalTerms()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        var createResult = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                Status = "Former",
                Memberships =
                [
                    new MembershipRequest(new DateOnly(2020, 1, 1), new DateOnly(2020, 12, 31), "Ended", [], null)
                ]
            },
            CancellationToken.None);
        var created = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<CreatedAtActionResult>(createResult.Result).Value);

        var result = await controller.UpdateMember(
            created.MemberId,
            new MemberProfileRequest
            {
                Memberships =
                [
                    new MembershipRequest(new DateOnly(2021, 1, 1), null, "Active", [], null)
                ]
            },
            CancellationToken.None);

        var profile = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(2, profile.Memberships.Count);
        Assert.Equal("Active", profile.Status);
        Assert.Equal(2, await dbContext.Memberships.CountAsync());
    }

    /// <summary>Prüft, dass ungültige Datumsangaben ein Profil und dessen Historie unverändert lassen.</summary>
    [Fact]
    public async Task InvalidMembershipDatesAreRejectedOnUpdateWithoutChangingTheProfile()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        var createResult = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                Status = "Active",
                Memberships =
                [
                    new MembershipRequest(new DateOnly(2024, 1, 1), null, "Active", [], null)
                ]
            },
            CancellationToken.None);
        var created = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<CreatedAtActionResult>(createResult.Result).Value);

        var result = await controller.UpdateMember(
            created.MemberId,
            new MemberProfileRequest
            {
                FirstName = "Grace",
                Memberships =
                [
                    new MembershipRequest(new DateOnly(2025, 1, 1), new DateOnly(2024, 12, 31), "Ended", [], null)
                ]
            },
            CancellationToken.None);

        Assert.Contains("Memberships[0].EndDate", ReadValidationErrors(result.Result).Keys);
        Assert.Equal("Ada", (await dbContext.Members.SingleAsync()).FirstName);
        Assert.Equal(new DateOnly(2024, 1, 1), (await dbContext.Memberships.SingleAsync()).StartDate);
        Assert.DoesNotContain(await dbContext.AuditEntries.ToListAsync(), entry => entry.Action == "MemberUpdated");
    }

    /// <summary>Prüft, dass ein fehlender Mitgliedschaftsbeginn vor dem Speichern abgewiesen wird.</summary>
    [Fact]
    public async Task MissingMembershipStartDateIsRejected()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;

        var result = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                Status = "Active",
                Memberships = [new MembershipRequest(default, null, "Active", [], null)]
            },
            CancellationToken.None);

        Assert.Contains("Memberships[0].StartDate", ReadValidationErrors(result.Result).Keys);
        Assert.Empty(await dbContext.Members.ToListAsync());
    }

    /// <summary>Prüft, dass ein als beendet markierter Zeitraum zwingend ein Enddatum enthält.</summary>
    /// <summary>Zeigt im Profil die Zahlerrolle, den abweichenden Zahler und die Mitglieder, für die gezahlt wird.</summary>
    [Fact]
    public async Task ProfileShowsPayerAndPaidForMembers()
    {
        var (controller, db) = CreateController();
        await using var disposableDb = db;
        var payer = new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = (await db.Organizations.SingleAsync()).OrganizationId,
            MemberType = "Person", FirstName = "Mia", LastName = "Zahler", Status = "Active", PaysForOthers = true
        };
        var dependent = new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = payer.OrganizationId,
            MemberType = "Person", FirstName = "Tom", LastName = "Kind", Status = "Active"
        };
        db.Members.AddRange(payer, dependent);
        db.ContributionPayerAssignments.Add(new ContributionPayerAssignment
        {
            OrganizationId = payer.OrganizationId, MemberId = dependent.MemberId, PayerMemberId = payer.MemberId
        });
        await db.SaveChangesAsync();
        var payerProfile = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await controller.GetMember(payer.MemberId, default)).Result).Value);
        Assert.True(payerProfile.PaysForOthers);
        Assert.Equal("Tom Kind", Assert.Single(payerProfile.PaidForMembers).Name);
        Assert.Null(payerProfile.PayerMemberId);
        Assert.Null(payerProfile.ExternalPayerName);
        var dependentProfile = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>((await controller.GetMember(dependent.MemberId, default)).Result).Value);
        Assert.False(dependentProfile.PaysForOthers);
        Assert.Empty(dependentProfile.PaidForMembers);
        Assert.Equal(payer.MemberId, dependentProfile.PayerMemberId);
        Assert.Equal("Mia Zahler", dependentProfile.PayerMemberName);
    }

    /// <summary>Prüft, dass beendete Mitgliedschaften zwingend ein Enddatum besitzen.</summary>
    [Fact]
    public async Task EndedMembershipRequiresAnEndDate()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;

        var result = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                Status = "Former",
                Memberships = [new MembershipRequest(new DateOnly(2024, 1, 1), null, "Ended", [], null)]
            },
            CancellationToken.None);

        Assert.Contains("Memberships[0].EndDate", ReadValidationErrors(result.Result).Keys);
        Assert.Empty(await dbContext.Members.ToListAsync());
    }

    /// <summary>Speichert die Markierung „Keine Bankverbindung“, erhält sie bei Teiländerungen und protokolliert Wechsel.</summary>
    [Fact]
    public async Task ProfileStoresNoBankAccountFlagAndAuditsChanges()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        var createResult = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                Status = "Active",
                HasNoBankAccount = true
            },
            CancellationToken.None);
        var created = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<CreatedAtActionResult>(createResult.Result).Value);
        Assert.True(created.HasNoBankAccount);

        var partial = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>(
            (await controller.UpdateMember(created.MemberId,
                new MemberProfileRequest { FirstName = "Grace" }, CancellationToken.None)).Result).Value);
        Assert.True(partial.HasNoBankAccount);

        var updated = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>(
            (await controller.UpdateMember(created.MemberId,
                new MemberProfileRequest { HasNoBankAccount = false }, CancellationToken.None)).Result).Value);
        Assert.False(updated.HasNoBankAccount);
        var auditEntry = await dbContext.AuditEntries.SingleAsync(entry =>
            entry.Action == "MemberUpdated" && entry.ChangeSummary.Contains(nameof(Member.HasNoBankAccount)));
        Assert.Equal(created.MemberId, auditEntry.EntityId);
    }

    /// <summary>Speichert E-Mail-Einwilligung und Automatisierungseinstellung, erhält sie bei Teiländerungen und protokolliert Wechsel.</summary>
    [Fact]
    public async Task ProfileStoresEmailConsentSettingsAndAuditsChanges()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        var created = Assert.IsType<MemberProfileResponse>(Assert.IsType<CreatedAtActionResult>((
            await controller.CreateMember(new MemberProfileRequest
            {
                MemberType = "Person", FirstName = "Ada", LastName = "Lovelace", BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(), Status = "Active", EmailConsentStatus = "Granted", AutomatedEmailsEnabled = true
            }, CancellationToken.None)).Result).Value);
        Assert.Equal("Granted", created.EmailConsentStatus);
        Assert.True(created.AutomatedEmailsEnabled);
        var partial = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>((
            await controller.UpdateMember(created.MemberId, new MemberProfileRequest { FirstName = "Grace" }, CancellationToken.None)).Result).Value);
        Assert.Equal("Granted", partial.EmailConsentStatus);
        Assert.True(partial.AutomatedEmailsEnabled);
        var updated = Assert.IsType<MemberProfileResponse>(Assert.IsType<OkObjectResult>((
            await controller.UpdateMember(created.MemberId,
                new MemberProfileRequest { EmailConsentStatus = "Revoked", AutomatedEmailsEnabled = false }, CancellationToken.None)).Result).Value);
        Assert.Equal("Revoked", updated.EmailConsentStatus);
        Assert.False(updated.AutomatedEmailsEnabled);
        var audit = await dbContext.AuditEntries.SingleAsync(entry =>
            entry.Action == "MemberUpdated" && entry.ChangeSummary.Contains(nameof(Member.EmailConsentStatus)));
        Assert.Equal(created.MemberId, audit.EntityId);
    }

    /// <summary>Speichert das optionale Geschlecht, erhält es bei anderen Änderungen, entfernt es auf Wunsch und lehnt unbekannte Werte ab.</summary>
    [Fact]
    public async Task ProfileStoresOptionalGender()
    {
        var (controller, dbContext) = CreateController();
        await using var disposableDb = dbContext;
        var created = Assert.IsType<MemberProfileResponse>(Assert.IsType<CreatedAtActionResult>((
            await controller.CreateMember(new MemberProfileRequest
            {
                MemberType = "Person", FirstName = "Ada", LastName = "Lovelace", BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(), Status = "Active", Gender = "w"
            }, CancellationToken.None)).Result).Value);
        Assert.Equal("w", created.Gender);

        await controller.UpdateMember(created.MemberId, new MemberProfileRequest { FirstName = "Grace" }, CancellationToken.None);
        Assert.Equal("w", (await dbContext.Members.SingleAsync()).Gender);
        await controller.UpdateMember(created.MemberId, new MemberProfileRequest { Gender = "x" }, CancellationToken.None);
        Assert.Equal("w", (await dbContext.Members.SingleAsync()).Gender);
        controller.ModelState.Clear();
        await controller.UpdateMember(created.MemberId, new MemberProfileRequest { Gender = "" }, CancellationToken.None);
        Assert.Null((await dbContext.Members.SingleAsync()).Gender);
    }

    /// <summary>Prüft, dass Profiländerungen protokolliert werden und die geänderten Werte zurückliefern.</summary>
    [Fact]
    public async Task UpdatingProfileWritesAnAuditEntry()
    {
        var (controller, dbContext) = CreateController();
        var createResult = await controller.CreateMember(
            new MemberProfileRequest
            {
                MemberType = "Person",
                FirstName = "Ada",
                LastName = "Lovelace",
                BirthDate = new DateOnly(1990, 1, 1),
                Address = ValidAddress(),
                Status = "Active"
            },
            CancellationToken.None);
        var created = Assert.IsType<MemberProfileResponse>(
            Assert.IsType<CreatedAtActionResult>(createResult.Result).Value);

        var updateResult = await controller.UpdateMember(
            created.MemberId,
            new MemberProfileRequest { FirstName = "Grace" },
            CancellationToken.None);

        Assert.Equal("Grace", Assert.IsType<MemberProfileResponse>(
            Assert.IsType<OkObjectResult>(updateResult.Result).Value).FirstName);
        var auditEntry = await dbContext.AuditEntries.SingleAsync(entry => entry.Action == "MemberUpdated");
        Assert.Equal(created.MemberId, auditEntry.EntityId);
        Assert.Contains(nameof(MemberProfileRequest.FirstName), auditEntry.ChangeSummary);
    }

    /// <summary>Erstellt einen Controller mit einer isolierten Datenbank und authentifizierten Claims.</summary>
    private static (MemberProfilesController Controller, WeVereinDbContext DbContext) CreateController()
    {
        var options = new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var dbContext = new WeVereinDbContext(options);
        var organizationId = Guid.NewGuid();
        dbContext.Organizations.Add(new Organization
        {
            OrganizationId = organizationId, Name = "Verein", Settings = """{"allowOrganizationMembers":true}"""
        });
        dbContext.SaveChanges();
        var administratorId = Guid.NewGuid();
        var identity = new ClaimsIdentity(
        [
            new Claim("organization_id", organizationId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, administratorId.ToString()),
            new Claim("permission", "members.read"),
            new Claim("permission", "members.write")
        ], "test");
        var controller = new MemberProfilesController(dbContext)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
        return (controller, dbContext);
    }

    /// <summary>Erzeugt eine vollständige, für Profiltests gültige Beispieladresse.</summary>
    private static MemberAddressRequest ValidAddress() =>
        new()
        {
            Street = "1 Main Street",
            City = "London",
            PostalCode = "SW1A 1AA"
        };

    /// <summary>Extrahiert die Feldfehler aus einer Validierungsantwort des Controllers.</summary>
    private static IDictionary<string, string[]> ReadValidationErrors(IActionResult? result)
    {
        var objectResult = Assert.IsType<ObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        return problem.Errors;
    }
}
