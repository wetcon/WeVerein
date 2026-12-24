using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

public interface IContactService
{
    Task<ContactListResponse> ListAsync(Guid organizationId, ContactQuery query, CancellationToken cancellationToken);
    Task<byte[]> ExportAsync(Guid organizationId, ContactQuery query, CancellationToken cancellationToken);
    Task<ContactResponse?> GetAsync(Guid organizationId, Guid contactId, CancellationToken cancellationToken);
    Task<bool> MemberExistsAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken);
    Task<ContactResponse> CreateAsync(Guid organizationId, Guid actorId, ContactRequest request, CancellationToken cancellationToken);
    Task<ContactResponse?> ReplaceAsync(Guid organizationId, Guid actorId, Guid contactId, ContactRequest request, CancellationToken cancellationToken);
    Task<ContactResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid contactId, PartialContactRequest request, CancellationToken cancellationToken);
}
