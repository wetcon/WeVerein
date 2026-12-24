using System.ComponentModel.DataAnnotations;
using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "ContactsRead")]
[Route("api/contacts")]
public sealed class ContactsController(IContactService contacts) : ControllerBase
{
    /// <summary>Lists contacts in the current organization.</summary>
    [HttpGet]
    public async Task<ActionResult<ContactListResponse>> List([FromQuery] ContactQuery query, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        if (query.Page < 1 || query.PageSize is < 1 or > 100 || (long)(query.Page - 1) * query.PageSize > int.MaxValue)
        {
            ModelState.AddModelError(nameof(query.Page), "Page must be positive and PageSize must be between 1 and 100.");
        }
        if (query.ContactType is not null && query.ContactType is not ("Person" or "Company"))
        {
            ModelState.AddModelError(nameof(query.ContactType), "ContactType must be Person or Company.");
        }
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        return Ok(await contacts.ListAsync(organizationId, query, cancellationToken));
    }

    /// <summary>Exports all contacts matching the current filters as CSV.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] ContactQuery query, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        if (query.ContactType is not null && query.ContactType is not ("Person" or "Company"))
            ModelState.AddModelError(nameof(query.ContactType), "ContactType must be Person or Company.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var csv = await contacts.ExportAsync(organizationId, query, cancellationToken);
        return File(csv, "text/csv; charset=utf-8", "contacts.csv");
    }

    /// <summary>Gets one contact in the current organization.</summary>
    [HttpGet("{contactId:guid}")]
    public async Task<ActionResult<ContactResponse>> Get(Guid contactId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var contact = await contacts.GetAsync(organizationId, contactId, cancellationToken);
        return contact is null ? NotFound() : Ok(contact);
    }

    /// <summary>Creates a contact.</summary>
    [HttpPost]
    [Authorize(Policy = "ContactsWrite")]
    public async Task<ActionResult<ContactResponse>> Create(ContactRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        await ValidateAsync(organizationId, request, cancellationToken);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var contact = await contacts.CreateAsync(organizationId, actorId, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { contactId = contact.ContactId }, contact);
    }

    /// <summary>Replaces all fields of a contact.</summary>
    [HttpPut("{contactId:guid}")]
    [Authorize(Policy = "ContactsWrite")]
    public async Task<ActionResult<ContactResponse>> Replace(Guid contactId, ContactRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        await ValidateAsync(organizationId, request, cancellationToken);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var contact = await contacts.ReplaceAsync(organizationId, actorId, contactId, request, cancellationToken);
        return contact is null ? NotFound() : Ok(contact);
    }

    /// <summary>Partially updates a contact.</summary>
    [HttpPatch("{contactId:guid}")]
    [Authorize(Policy = "ContactsWrite")]
    public async Task<ActionResult<ContactResponse>> Update(Guid contactId, [FromBody] PartialContactRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (!string.IsNullOrWhiteSpace(request.Email) && !new EmailAddressAttribute().IsValid(request.Email.Trim()))
            ModelState.AddModelError(nameof(request.Email), "Email is invalid.");
        if (request.FirstName?.Length > 100 || request.LastName?.Length > 100 ||
            request.CompanyName?.Length > 200 || request.Email?.Length > 320 ||
            request.Phone?.Length > 100 || request.Address?.Length > 1000 || request.Notes?.Length > 5000)
            ModelState.AddModelError(nameof(request), "One or more contact fields exceed their maximum length.");
        if (request.EmailConsentStatus is not null and not ("Unknown" or "Granted" or "Revoked"))
            ModelState.AddModelError(nameof(request.EmailConsentStatus), "EmailConsentStatus must be Unknown, Granted or Revoked.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var contact = await contacts.UpdateAsync(organizationId, actorId, contactId, request, cancellationToken);
        return contact is null ? NotFound() : Ok(contact);
    }

    private async Task ValidateAsync(Guid organizationId, ContactRequest request, CancellationToken cancellationToken)
    {
        if (request.ContactType is not ("Person" or "Company"))
            ModelState.AddModelError(nameof(request.ContactType), "ContactType must be Person or Company.");
        if (request.ContactType == "Company" && string.IsNullOrWhiteSpace(request.CompanyName))
            ModelState.AddModelError(nameof(request.CompanyName), "CompanyName is required for a company.");
        if (!string.IsNullOrWhiteSpace(request.Email) && !new EmailAddressAttribute().IsValid(request.Email.Trim()))
            ModelState.AddModelError(nameof(request.Email), "Email is invalid.");
        if (request.FirstName?.Length > 100 || request.LastName?.Length > 100 ||
            request.CompanyName?.Length > 200 || request.Email?.Length > 320 ||
            request.Phone?.Length > 100 || request.Address?.Length > 1000 || request.Notes?.Length > 5000)
            ModelState.AddModelError(nameof(request), "One or more contact fields exceed their maximum length.");
        if (request.EmailConsentStatus is not null and not ("Unknown" or "Granted" or "Revoked"))
            ModelState.AddModelError(nameof(request.EmailConsentStatus), "EmailConsentStatus must be Unknown, Granted or Revoked.");
        if (request.MemberId is { } memberId && !await contacts.MemberExistsAsync(organizationId, memberId, cancellationToken))
            ModelState.AddModelError(nameof(request.MemberId), "The selected member is not available in this organization.");
    }
}
