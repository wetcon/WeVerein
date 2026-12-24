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

public sealed class ContactsTests
{
    [Fact]
    public async Task ValidatesCompanyEmailAndMemberOrganization()
    {
        await using var db = CreateDatabase();
        var foreignMember = new Member
        {
            MemberId = Guid.NewGuid(), OrganizationId = Guid.NewGuid(), MemberType = "Person", Status = "Active"
        };
        db.Members.Add(foreignMember);
        await db.SaveChangesAsync();
        var controller = CreateController(db, Guid.NewGuid(), Guid.NewGuid());

        var result = await controller.Create(new ContactRequest
        {
            ContactType = "Company", Email = "not-an-email", MemberId = foreignMember.MemberId
        }, CancellationToken.None);

        var errors = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value).Errors;
        Assert.Contains(nameof(ContactRequest.CompanyName), errors.Keys);
        Assert.Contains(nameof(ContactRequest.Email), errors.Keys);
        Assert.Contains(nameof(ContactRequest.MemberId), errors.Keys);
        Assert.Empty(await db.Contacts.ToListAsync());
    }

    [Fact]
    public async Task FiltersContactsAndKeepsLinkedMembersWithinTheOrganization()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        db.Members.Add(new Member { MemberId = memberId, OrganizationId = organizationId, MemberType = "Person", Status = "Active" });
        await db.SaveChangesAsync();
        var controller = CreateController(db, organizationId, actorId);
        var result = await controller.Create(new ContactRequest
        {
            ContactType = "Company", CompanyName = "Beispiel GmbH", Email = "info@example.invalid", MemberId = memberId
        }, CancellationToken.None);
        var contact = Assert.IsType<ContactResponse>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
        await CreateController(db, Guid.NewGuid(), Guid.NewGuid()).Create(new ContactRequest
        {
            ContactType = "Company", CompanyName = "Beispiel GmbH", Email = "info@example.invalid"
        }, CancellationToken.None);

        var list = await controller.List(new ContactQuery
        {
            Name = "BEISPIEL", ContactType = "Company", Email = "example.invalid"
        }, CancellationToken.None);
        var filtered = Assert.IsType<ContactListResponse>(Assert.IsType<OkObjectResult>(list.Result).Value);
        Assert.Equal(memberId, Assert.Single(filtered.Items).MemberId);
        Assert.Equal(1, filtered.TotalCount);
        Assert.IsType<NotFoundResult>((await CreateController(db, Guid.NewGuid(), Guid.NewGuid())
            .Get(contact.ContactId, CancellationToken.None)).Result);
        Assert.Contains(await db.AuditEntries.ToListAsync(), entry =>
            entry.EntityId == contact.ContactId && entry.AdministratorId == actorId && entry.Action == "ContactCreated");
    }

    [Fact]
    public async Task FiltersPersonByFullName()
    {
        await using var db = CreateDatabase();
        var controller = CreateController(db, Guid.NewGuid(), Guid.NewGuid());
        await controller.Create(new ContactRequest
        {
            ContactType = "Person", FirstName = "Anna", LastName = "Berger"
        }, CancellationToken.None);

        var result = await controller.List(new ContactQuery { Name = "anna berger" }, CancellationToken.None);
        var response = Assert.IsType<ContactListResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("Berger", Assert.Single(response.Items).LastName);
    }

    [Fact]
    public async Task ExportIncludesAllFilteredContactsOnlyFromCurrentOrganization()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        for (var index = 0; index < 105; index++)
        {
            db.Contacts.Add(new Contact
            {
                ContactId = Guid.NewGuid(), OrganizationId = organizationId,
                ContactType = "Company", CompanyName = $"Match {index}", Email = "info@example.invalid"
            });
        }
        db.Contacts.AddRange(
            new Contact { ContactId = Guid.NewGuid(), OrganizationId = organizationId, ContactType = "Person", FirstName = "Other" },
            new Contact { ContactId = Guid.NewGuid(), OrganizationId = Guid.NewGuid(), ContactType = "Company", CompanyName = "Match foreign" });
        await db.SaveChangesAsync();

        var result = await CreateController(db, organizationId, Guid.NewGuid()).Export(
            new ContactQuery { Name = "MATCH", ContactType = "Company", Email = "example.invalid", PageSize = 1 },
            CancellationToken.None);
        var csv = Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(result).FileContents).TrimStart('\uFEFF');
        Assert.Equal(106, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.DoesNotContain("Match foreign", csv);
        Assert.DoesNotContain("Other", csv);
    }

    [Fact]
    public async Task ExportEscapesCsvAndNeutralizesSpreadsheetFormulas()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        db.Contacts.Add(new Contact
        {
            ContactId = Guid.NewGuid(), OrganizationId = organizationId, ContactType = "Person",
            FirstName = " =1+1", LastName = "Test, \"Example\"", Notes = " \tmalicious"
        });
        await db.SaveChangesAsync();
        var result = await CreateController(db, organizationId, Guid.NewGuid()).Export(new ContactQuery(), CancellationToken.None);
        var csv = Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(result).FileContents);
        Assert.Contains("\"' =1+1\"", csv);
        Assert.Contains("\"Test, \"\"Example\"\"\"", csv);
        Assert.Contains("\"' \tmalicious\"", csv);
    }

    [Fact]
    public async Task ExportRejectsInvalidContactType()
    {
        await using var db = CreateDatabase();
        var result = await CreateController(db, Guid.NewGuid(), Guid.NewGuid())
            .Export(new ContactQuery { ContactType = "invalid" }, CancellationToken.None);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result).Value);
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ContactsController CreateController(WeVereinDbContext db, Guid organizationId, Guid actorId)
    {
        var identity = new ClaimsIdentity(
            [new Claim("organization_id", organizationId.ToString()), new Claim(ClaimTypes.NameIdentifier, actorId.ToString())], "test");
        return new ContactsController(new ContactService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
    }
}
