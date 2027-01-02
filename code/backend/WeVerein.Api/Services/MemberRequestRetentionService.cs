using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Entfernt abgelaufene Belege von Mitgliedsanträgen und protokolliert die Löschung.</summary>
public sealed class MemberRequestRetentionService(WeVereinDbContext db)
{
    /// <summary>Löscht alle Belege, deren Aufbewahrungsfrist in der Zeitzone ihrer Organisation abgelaufen ist.</summary>
    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        var organizationIds = await db.Organizations.AsNoTracking()
            .Select(item => item.OrganizationId).ToListAsync(cancellationToken);
        var deleted = 0;
        foreach (var organizationId in organizationIds)
        {
            var today = await OrganizationClock.GetLocalTodayAsync(db, organizationId, cancellationToken);
            var expired = await db.MemberRequestAttachments
                .Where(item => item.OrganizationId == organizationId &&
                    item.RetainUntil != null && item.RetainUntil < today)
                .OrderBy(item => item.MemberRequestAttachmentId)
                .ToListAsync(cancellationToken);
            if (expired.Count == 0) continue;
            var administratorId = await db.Users.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId)
                .OrderBy(item => item.Id).Select(item => item.Id).FirstOrDefaultAsync(cancellationToken);
            if (administratorId != Guid.Empty)
                foreach (var attachment in expired)
                    db.AuditEntries.Add(new AuditEntry
                    {
                        AuditEntryId = Guid.NewGuid(),
                        OrganizationId = organizationId,
                        AdministratorId = administratorId,
                        EntityType = "MemberRequestAttachment",
                        EntityId = attachment.MemberRequestAttachmentId,
                        Action = "MemberRequestAttachmentDeleted",
                        OccurredAt = DateTimeOffset.UtcNow,
                        ChangeSummary = "Beleg nach Ablauf der Aufbewahrungsfrist gelöscht."
                    });
            db.MemberRequestAttachments.RemoveRange(expired);
            await db.SaveChangesAsync(cancellationToken);
            deleted += expired.Count;
        }
        return deleted;
    }
}
