using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace WeVerein.Api.Services;

public sealed class ContactService(WeVereinDbContext db) : IContactService
{
    public async Task<ContactListResponse> ListAsync(Guid organizationId, ContactQuery query, CancellationToken cancellationToken)
    {
        var contacts = Filter(organizationId, query);
        var total = await contacts.CountAsync(cancellationToken);
        var items = await contacts.OrderBy(contact => contact.LastName)
            .ThenBy(contact => contact.CompanyName)
            .ThenBy(contact => contact.ContactId)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(contact => new ContactResponse(contact.ContactId, contact.ContactType, contact.FirstName,
                contact.LastName, contact.CompanyName, contact.Email, contact.Phone, contact.Address, contact.Notes,
                contact.MemberId, contact.EmailConsentStatus))
            .ToListAsync(cancellationToken);
        return new ContactListResponse(items, total, query.Page, query.PageSize);
    }

    public async Task<byte[]> ExportAsync(Guid organizationId, ContactQuery query, CancellationToken cancellationToken)
    {
        await using var output = new MemoryStream();
        await using var writer = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        await writer.WriteLineAsync("ContactId,ContactType,FirstName,LastName,CompanyName,Email,Phone,Address,Notes,MemberId,EmailConsentStatus");
        var contacts = Filter(organizationId, query).OrderBy(contact => contact.LastName)
            .ThenBy(contact => contact.CompanyName).ThenBy(contact => contact.ContactId);
        await foreach (var contact in contacts.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            var fields = new[]
            {
                contact.ContactId.ToString(), contact.ContactType, contact.FirstName, contact.LastName,
                contact.CompanyName, contact.Email, contact.Phone, contact.Address, contact.Notes,
                contact.MemberId?.ToString(), contact.EmailConsentStatus
            };
            await writer.WriteLineAsync(string.Join(",", fields.Select(CsvExport.Escape)));
        }
        await writer.FlushAsync(cancellationToken);
        return output.ToArray();
    }

    private IQueryable<Contact> Filter(Guid organizationId, ContactQuery query)
    {
        var contacts = db.Contacts.AsNoTracking().Where(contact => contact.OrganizationId == organizationId);
        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            var name = query.Name.Trim().ToLowerInvariant();
            contacts = contacts.Where(contact =>
                (contact.FirstName != null && contact.FirstName.ToLower().Contains(name)) ||
                (contact.LastName != null && contact.LastName.ToLower().Contains(name)) ||
                ((contact.FirstName ?? "") + " " + (contact.LastName ?? "")).ToLower().Contains(name) ||
                (contact.CompanyName != null && contact.CompanyName.ToLower().Contains(name)));
        }

        if (!string.IsNullOrWhiteSpace(query.ContactType))
        {
            contacts = contacts.Where(contact => contact.ContactType == query.ContactType);
        }

        if (!string.IsNullOrWhiteSpace(query.Email))
        {
            var email = query.Email.Trim().ToLowerInvariant();
            contacts = contacts.Where(contact => contact.Email != null && contact.Email.ToLower().Contains(email));
        }

        return contacts;
    }

    public async Task<ContactResponse?> GetAsync(Guid organizationId, Guid contactId, CancellationToken cancellationToken)
    {
        var contact = await db.Contacts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ContactId == contactId, cancellationToken);
        return contact is null ? null : ToResponse(contact);
    }

    public Task<bool> MemberExistsAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AnyAsync(member => member.OrganizationId == organizationId && member.MemberId == memberId, cancellationToken);

    public async Task<ContactResponse> CreateAsync(Guid organizationId, Guid actorId, ContactRequest request, CancellationToken cancellationToken)
    {
        var contact = new Contact { ContactId = Guid.NewGuid(), OrganizationId = organizationId, ContactType = request.ContactType! };
        Apply(contact, request);
        db.Contacts.Add(contact);
        Audit(organizationId, actorId, contact.ContactId, "ContactCreated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(contact);
    }

    public async Task<ContactResponse?> ReplaceAsync(
        Guid organizationId, Guid actorId, Guid contactId, ContactRequest request, CancellationToken cancellationToken)
    {
        var contact = await db.Contacts.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.ContactId == contactId, cancellationToken);
        if (contact is null) return null;
        Apply(contact, request);
        Audit(organizationId, actorId, contactId, "ContactUpdated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(contact);
    }

    public async Task<ContactResponse?> UpdateAsync(
        Guid organizationId, Guid actorId, Guid contactId, PartialContactRequest request, CancellationToken cancellationToken)
    {
        var contact = await db.Contacts.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.ContactId == contactId, cancellationToken);
        if (contact is null) return null;
        
        if (request.FirstName is not null) contact.FirstName = Normalize(request.FirstName);
        if (request.LastName is not null) contact.LastName = Normalize(request.LastName);
        if (request.CompanyName is not null) contact.CompanyName = Normalize(request.CompanyName);
        if (request.Email is not null) contact.Email = Normalize(request.Email);
        if (request.Phone is not null) contact.Phone = Normalize(request.Phone);
        if (request.Address is not null) contact.Address = Normalize(request.Address);
        if (request.Notes is not null) contact.Notes = Normalize(request.Notes);
        if (request.MemberId is not null) contact.MemberId = request.MemberId;
        if (request.EmailConsentStatus is not null) contact.EmailConsentStatus = request.EmailConsentStatus;
        
        Audit(organizationId, actorId, contactId, "ContactUpdated");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(contact);
    }

    private static void Apply(Contact contact, ContactRequest request)
    {
        contact.ContactType = request.ContactType!;
        contact.FirstName = Normalize(request.FirstName);
        contact.LastName = Normalize(request.LastName);
        contact.CompanyName = Normalize(request.CompanyName);
        contact.Email = Normalize(request.Email);
        contact.Phone = Normalize(request.Phone);
        contact.Address = Normalize(request.Address);
        contact.Notes = Normalize(request.Notes);
        contact.MemberId = request.MemberId;
        contact.EmailConsentStatus = request.EmailConsentStatus is "Granted" or "Revoked" ? request.EmailConsentStatus : "Unknown";
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ContactResponse ToResponse(Contact contact) =>
        new(contact.ContactId, contact.ContactType, contact.FirstName, contact.LastName, contact.CompanyName,
            contact.Email, contact.Phone, contact.Address, contact.Notes, contact.MemberId, contact.EmailConsentStatus);

    private void Audit(Guid organizationId, Guid actorId, Guid contactId, string action) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "Contact", EntityId = contactId, Action = action,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = action
        });
}
