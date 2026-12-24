using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

public interface IAuditEntryService
{
    Task<AuditEntryListResponse> GetEntriesAsync(
        Guid organizationId,
        AuditEntryQuery query,
        CancellationToken cancellationToken);
}
