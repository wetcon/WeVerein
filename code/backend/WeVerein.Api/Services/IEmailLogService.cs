using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

public interface IEmailLogService
{
    Task<EmailLogListResponse> GetEmailLogsAsync(
        Guid organizationId,
        EmailLogQuery query,
        CancellationToken cancellationToken);
    
    Task<EmailLogResponse?> GetEmailLogAsync(
        Guid organizationId,
        Guid emailLogId,
        CancellationToken cancellationToken);
    
    Task<EmailLogResponse> CreateEmailLogAsync(
        Guid organizationId,
        EmailLogRequest request,
        CancellationToken cancellationToken);
}

public sealed class EmailLogService(WeVereinDbContext dbContext) : IEmailLogService
{
    public async Task<EmailLogListResponse> GetEmailLogsAsync(
        Guid organizationId,
        EmailLogQuery query,
        CancellationToken cancellationToken)
    {
        var emailLogs = dbContext.EmailLogs
            .AsNoTracking()
            .Where(log => log.OrganizationId == organizationId);

        if (!string.IsNullOrWhiteSpace(query.Module))
        {
            emailLogs = emailLogs.Where(log => log.Module == query.Module);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            emailLogs = emailLogs.Where(log => log.Status == query.Status);
        }

        if (!string.IsNullOrWhiteSpace(query.Recipient))
        {
            emailLogs = emailLogs.Where(log => log.Recipient.Contains(query.Recipient));
        }

        if (query.SentAfter.HasValue)
        {
            emailLogs = emailLogs.Where(log => log.SentAt >= query.SentAfter.Value);
        }

        if (query.SentBefore.HasValue)
        {
            emailLogs = emailLogs.Where(log => log.SentAt <= query.SentBefore.Value);
        }

        var totalCount = await emailLogs.CountAsync(cancellationToken);
        var ordered = string.Equals(query.SortDirection, "asc", StringComparison.OrdinalIgnoreCase)
            ? emailLogs.OrderBy(log => log.SentAt)
            : emailLogs.OrderByDescending(log => log.SentAt);
        var items = await ordered
            .ThenBy(log => log.EmailLogId)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(log => ToResponse(log))
            .ToListAsync(cancellationToken);

        return new EmailLogListResponse(items, totalCount);
    }

    public async Task<EmailLogResponse?> GetEmailLogAsync(
        Guid organizationId,
        Guid emailLogId,
        CancellationToken cancellationToken)
    {
        var log = await dbContext.EmailLogs
            .AsNoTracking()
            .FirstOrDefaultAsync(
                l => l.OrganizationId == organizationId && l.EmailLogId == emailLogId,
                cancellationToken);

        return log is null ? null : ToResponse(log);
    }

    public async Task<EmailLogResponse> CreateEmailLogAsync(
        Guid organizationId,
        EmailLogRequest request,
        CancellationToken cancellationToken)
    {
        var log = new EmailLog
        {
            EmailLogId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Recipient = request.Recipient,
            Subject = request.Subject,
            Status = request.Status,
            Module = request.Module,
            RelatedEntityType = request.RelatedEntityType,
            RelatedEntityId = request.RelatedEntityId,
            Body = request.Body,
            ErrorMessage = request.ErrorMessage,
            SentAt = DateTimeOffset.UtcNow
        };

        dbContext.EmailLogs.Add(log);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToResponse(log);
    }

    private static EmailLogResponse ToResponse(EmailLog log) =>
        new(
            log.EmailLogId,
            log.Recipient,
            log.Subject,
            log.SentAt,
            log.Status,
            log.Module,
            log.RelatedEntityType,
            log.RelatedEntityId,
            log.Body,
            log.ErrorMessage);
}
