using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

public sealed class AuditEntryService(WeVereinDbContext dbContext) : IAuditEntryService
{
    public async Task<AuditEntryListResponse> GetEntriesAsync(
        Guid organizationId,
        AuditEntryQuery query,
        CancellationToken cancellationToken)
    {
        var entries = dbContext.AuditEntries.AsNoTracking()
            .Where(entry => entry.OrganizationId == organizationId);

        if (query.From is { } from)
        {
            var utcFrom = from.ToUniversalTime();
            entries = entries.Where(entry => entry.OccurredAt >= utcFrom);
        }

        if (query.To is { } to)
        {
            var utcTo = to.ToUniversalTime();
            entries = entries.Where(entry => entry.OccurredAt <= utcTo);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            var entityType = query.EntityType.Trim();
            entries = entries.Where(entry => entry.EntityType == entityType);
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            entries = entries.Where(entry => entry.Action == action);
        }

        var totalCount = await entries.CountAsync(cancellationToken);
        var items = await entries
            .OrderByDescending(entry => entry.OccurredAt)
            .ThenBy(entry => entry.AuditEntryId)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(entry => new AuditEntryResponse(
                entry.AuditEntryId,
                entry.AdministratorId,
                entry.Action,
                entry.EntityType,
                entry.EntityId,
                entry.OccurredAt,
                entry.ChangeSummary))
            .ToListAsync(cancellationToken);

        return new AuditEntryListResponse(items, totalCount, query.Page, query.PageSize);
    }
}
