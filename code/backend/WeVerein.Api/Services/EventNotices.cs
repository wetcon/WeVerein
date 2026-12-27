using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Bestimmt den Empfängerkreis und erstellt Hinweise innerhalb der Terminänderung.</summary>
public static class EventNotices
{
    public static readonly string[] Channels = ["ChangedInbox", "ChangedPush", "CancelledInbox", "CancelledPush"];

    /// <summary>Beschränkt den Zugriff auf aktive Mitgliederzugänge der Organisation.</summary>
    public static IQueryable<MemberAccount> Active(WeVereinDbContext db) => db.MemberAccounts.Where(a =>
        a.VerifiedAt != null && !a.IsBlocked && db.Members.Any(m => m.OrganizationId == a.OrganizationId &&
            m.MemberId == a.MemberId && !m.IsDeleted));

    /// <summary>Eine konkrete Antwort hat Vorrang vor dem Nachweis der Einladung.</summary>
    public static IQueryable<MemberAccount> Recipients(WeVereinDbContext db, Event item)
    {
        var answers = db.EventParticipations.Where(p => p.OrganizationId == item.OrganizationId && p.EventId == item.EventId);
        var invited = from r in db.EventInvitationRecipients
                      join i in db.EventInvitations on r.EventInvitationId equals i.EventInvitationId
                      where r.OrganizationId == item.OrganizationId && i.OrganizationId == item.OrganizationId && i.EventId == item.EventId
                      select r.MemberId;
        return Active(db).Where(a => a.OrganizationId == item.OrganizationId &&
            (answers.Any(p => p.MemberId == a.MemberId && p.Status == "Confirmed") ||
             (!answers.Any(p => p.MemberId == a.MemberId) && invited.Contains(a.MemberId))));
    }

    /// <summary>Verwendet die bestehenden Profileinstellungen, mit Opt-in für Push.</summary>
    public static bool Enabled(PortalPreference? preference, string key) =>
        MemberPortalService.ReadNotificationSettings(preference ?? new PortalPreference()).GetValueOrDefault(key, key.EndsWith("Inbox"));

    /// <summary>Ersetzt überholte Aufträge und speichert je Konto und Gerät höchstens einen neuen Auftrag.</summary>
    public static async Task CreateAsync(WeVereinDbContext db, Event item, string kind, string changes, PushTransport? push, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        item.Revision = Guid.NewGuid();
        var pending = await db.PushDeliveries.Where(x => x.Notice.EventId == item.EventId && x.Status == "Pending").ToListAsync(ct);
        foreach (var delivery in pending) delivery.Status = "Cancelled";
        if (item.EndsAt <= now) return;
        var accounts = await Recipients(db, item).AsNoTracking().ToListAsync(ct);
        if (accounts.Count == 0) return;
        var members = accounts.Select(a => a.MemberId).ToArray();
        var settings = await db.PortalPreferences.Where(x => x.OrganizationId == item.OrganizationId && members.Contains(x.MemberId))
            .ToDictionaryAsync(x => x.MemberId, ct);
        var simulated = push?.Simulated == true;
        var devices = await db.PushDevices.Where(x => x.OrganizationId == item.OrganizationId && x.Simulated == simulated)
            .Select(x => new { x.MemberAccountId, x.PushDeviceId }).ToListAsync(ct);
        var byAccount = devices.ToLookup(x => x.MemberAccountId);
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var groups = await db.GroupAssignments.Where(x => x.OrganizationId == item.OrganizationId &&
            (x.ValidFrom == null || x.ValidFrom <= today) && (x.ValidUntil == null || x.ValidUntil >= today))
            .Select(x => new { x.MemberId, x.GroupId }).ToListAsync(ct);
        var byMember = groups.ToLookup(x => x.MemberId, x => x.GroupId);
        foreach (var a in accounts)
        {
            if (!EventService.IsVisible(item, byMember[a.MemberId].ToHashSet())) continue;
            var preference = settings.GetValueOrDefault(a.MemberId);
            var inbox = Enabled(preference, kind + "Inbox");
            var send = push?.Enabled == true && Enabled(preference, kind + "Push") && byAccount.Contains(a.MemberAccountId);
            if (!inbox && !send) continue;
            var notice = new EventNotice
            {
                EventId = item.EventId, EventKey = item.Revision, OrganizationId = item.OrganizationId,
                MemberAccountId = a.MemberAccountId, CreatedAt = now, Kind = kind, Changes = changes,
                ShowInInbox = inbox, ExpiresAt = item.EndsAt < now.AddDays(1) ? item.EndsAt : now.AddDays(1)
            };
            db.EventNotices.Add(notice);
            if (send) foreach (var device in byAccount[a.MemberAccountId])
                db.PushDeliveries.Add(new PushDelivery { EventNoticeId = notice.EventNoticeId, PushDeviceId = device.PushDeviceId, NextAttemptAt = now });
        }
    }
}
