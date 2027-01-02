using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Chaträume, Mitgliedschaften, Nachrichten und Moderation.</summary>
public interface IChatService
{
    Task<IReadOnlyList<ChatRoomResponse>> GetRoomsAsync(Guid organizationId, Guid actorId, CancellationToken cancellationToken);
    Task<ChatOptionsResponse> GetOptionsAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<ChatRoomResponse> CreateGroupRoomAsync(Guid organizationId, Guid actorId, ChatRoomRequest request, CancellationToken cancellationToken);
    Task<ChatOptionsResponse> GetMemberOptionsAsync(Guid memberAccountId, CancellationToken cancellationToken);
    Task<ChatRoomResponse?> UpdateGroupRoomAsync(Guid organizationId, Guid actorId, Guid roomId, ChatRoomRequest request, CancellationToken cancellationToken);
    /// <summary>Entfernt einen Raum der eigenen Organisation mit seinem Verlauf.</summary>
    Task<bool> DeleteRoomAsync(Guid organizationId, Guid actorId, Guid roomId, CancellationToken cancellationToken);
    Task<ChatRoomResponse?> AddMembershipAsync(Guid organizationId, Guid actorId, Guid roomId, ChatMembershipRequest request, CancellationToken cancellationToken);
    Task<bool> RemoveMembershipAsync(Guid organizationId, Guid actorId, Guid roomId, Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ChatMessageResponse>?> GetRoomMessagesAsync(Guid organizationId, Guid roomId, CancellationToken cancellationToken);
    Task<ChatMessageResponse?> ModerateMessageAsync(Guid organizationId, Guid actorId, Guid messageId, ChatModerationRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<MemberChatRoomResponse>> GetMemberRoomsAsync(Guid memberAccountId, CancellationToken cancellationToken);
    Task<MemberChatRoomResponse> CreateOrGetDirectRoomAsync(Guid memberAccountId, Guid otherMemberId, CancellationToken cancellationToken);
    Task<MemberChatRoomResponse> JoinRoomAsync(Guid memberAccountId, Guid roomId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ChatMessageResponse>> GetMemberMessagesAsync(Guid memberAccountId, Guid roomId, CancellationToken cancellationToken);
    Task MarkReadAsync(Guid memberAccountId, Guid roomId, ChatReadRequest request, CancellationToken cancellationToken);
    Task<ChatMessageResponse> SendMessageAsync(Guid memberAccountId, Guid roomId, ChatMessageRequest request, CancellationToken cancellationToken);
    Task<ChatMessageResponse> ReportMessageAsync(Guid memberAccountId, Guid messageId, ChatReportRequest request, CancellationToken cancellationToken);
}

/// <summary>Implementiert Direkt- und Gruppenchats mit Gruppenbindung, Meldungen und Moderation.</summary>
public sealed class ChatService(WeVereinDbContext db) : IChatService
{
    /// <summary>Liefert alle Chaträume der Organisation für die Verwaltung.</summary>
    public async Task<IReadOnlyList<ChatRoomResponse>> GetRoomsAsync(Guid organizationId, Guid actorId, CancellationToken cancellationToken) =>
        await BuildAdminRoomsAsync(organizationId, await db.ChatRooms.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId).OrderBy(item => item.Name).ThenBy(item => item.ChatRoomId)
            .ToListAsync(cancellationToken), cancellationToken);

    /// <summary>Liefert aktive Mitglieder und Gruppen für die Chatverwaltung.</summary>
    public async Task<ChatOptionsResponse> GetOptionsAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            !item.IsDeleted && item.Status == "Active").ToListAsync(cancellationToken);
        var memberOptions = members.Select(item => new MemberOptionResponse(item.MemberId, MemberPortalAccess.DisplayName(item)))
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var groups = await db.Groups.AsNoTracking().Where(item => item.OrganizationId == organizationId && !item.IsDeleted)
            .OrderBy(item => item.Name).Select(item => new GroupOptionResponse(item.GroupId, item.Name)).ToListAsync(cancellationToken);
        return new ChatOptionsResponse(memberOptions, groups);
    }

    /// <summary>Liefert aktive Mitglieder der eigenen Organisation für die Auswahl eines Direktchats.</summary>
    public async Task<ChatOptionsResponse> GetMemberOptionsAsync(Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, member, _) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId &&
            !item.IsDeleted && item.Status == "Active" && item.MemberId != member.MemberId).ToListAsync(cancellationToken);
        var options = members.Select(item => new MemberOptionResponse(item.MemberId, MemberPortalAccess.DisplayName(item)))
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        return new ChatOptionsResponse(options, []);
    }

    /// <summary>Legt einen Gruppenchat an und protokolliert ihn.</summary>
    public async Task<ChatRoomResponse> CreateGroupRoomAsync(Guid organizationId, Guid actorId, ChatRoomRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.RoomType) && request.RoomType.Trim() != "Group")
            throw new ArgumentException("Über die Verwaltung können nur Gruppenchats angelegt werden.");
        var (name, groupId, isPublic, postingPolicy) = await ValidateGroupRoomAsync(organizationId, request, cancellationToken);
        var room = new ChatRoom
        {
            ChatRoomId = Guid.NewGuid(), OrganizationId = organizationId, Name = name, RoomType = "Group",
            GroupId = groupId, PostingPolicy = postingPolicy, ReactionPolicy = "Disabled", IsPublic = isPublic
        };
        db.ChatRooms.Add(room);
        AddAudit(organizationId, actorId, room.ChatRoomId, "ChatRoomCreated", "Gruppenchat angelegt.");
        await db.SaveChangesAsync(cancellationToken);
        return (await BuildAdminRoomsAsync(organizationId, [room], cancellationToken))[0];
    }

    /// <summary>Ändert Name, Gruppenbindung, Sichtbarkeit und Schreibregel eines Gruppenchats.</summary>
    public async Task<ChatRoomResponse?> UpdateGroupRoomAsync(Guid organizationId, Guid actorId, Guid roomId, ChatRoomRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var room = await db.ChatRooms.SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ChatRoomId == roomId, cancellationToken);
        if (room is null) return null;
        if (room.RoomType != "Group") throw new ArgumentException("Direktchats können nicht über die Verwaltung geändert werden.");
        if (!string.IsNullOrWhiteSpace(request.RoomType) && request.RoomType.Trim() != "Group")
            throw new ArgumentException("Über die Verwaltung können nur Gruppenchats geändert werden.");
        var (name, groupId, isPublic, postingPolicy) = await ValidateGroupRoomAsync(organizationId,
            new ChatRoomRequest { Name = request.Name ?? room.Name, GroupId = request.GroupId ?? room.GroupId,
                IsPublic = request.IsPublic ?? room.IsPublic, PostingPolicy = request.PostingPolicy ?? room.PostingPolicy },
            cancellationToken);
        room.Name = name; room.GroupId = groupId; room.IsPublic = isPublic; room.PostingPolicy = postingPolicy;
        AddAudit(organizationId, actorId, room.ChatRoomId, "ChatRoomUpdated", "Gruppenchat geändert.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildAdminRoomsAsync(organizationId, [room], cancellationToken))[0];
    }

    /// <summary>Löscht einen Chat mit Nachrichten und Mitgliedschaften und protokolliert den Vorgang.</summary>
    public async Task<bool> DeleteRoomAsync(Guid organizationId, Guid actorId, Guid roomId, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var room = await db.ChatRooms.SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ChatRoomId == roomId, cancellationToken);
        if (room is null) return false;

        // Die Fremdschlüssel entfernen Nachrichten und Mitgliedschaften mit dem Raum.
        db.ChatRooms.Remove(room);
        AddAudit(organizationId, actorId, roomId, "ChatRoomDeleted", "Chat samt Verlauf gelöscht.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Fügt ein Mitglied einem Gruppenchat hinzu oder ändert dessen Rolle.</summary>
    public async Task<ChatRoomResponse?> AddMembershipAsync(Guid organizationId, Guid actorId, Guid roomId, ChatMembershipRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var room = await db.ChatRooms.SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ChatRoomId == roomId, cancellationToken);
        if (room is null) return null;
        if (room.RoomType != "Group") throw new ArgumentException("Direktchats werden automatisch verwaltet.");
        if (request.MemberId is not { } memberId || memberId == Guid.Empty) throw new ArgumentException("MemberId is required.");
        var role = string.IsNullOrWhiteSpace(request.Role) ? "Member" : request.Role.Trim();
        if (role is not ("Member" or "RoomAdmin")) throw new ArgumentException("Role must be Member or RoomAdmin.");
        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
            item.MemberId == memberId && !item.IsDeleted && item.Status == "Active", cancellationToken)
            ?? throw new ArgumentException("Das Mitglied ist nicht verfügbar.");
        if (room.GroupId is { } groupId)
        {
            var groups = await MemberPortalAccess.ActiveGroupIdsAsync(db, organizationId, memberId, cancellationToken);
            if (!groups.Contains(groupId)) throw new ArgumentException("Das Mitglied gehört nicht zur gebundenen Gruppe.");
        }
        var existing = await db.ChatMemberships.SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
            item.ChatRoomId == roomId && item.MemberId == memberId, cancellationToken);
        if (existing is null)
            db.ChatMemberships.Add(new ChatMembership
            {
                OrganizationId = organizationId, ChatRoomId = roomId, MemberId = memberId,
                JoinedAt = DateTimeOffset.UtcNow, Role = role
            });
        else existing.Role = role;
        AddAudit(organizationId, actorId, roomId, "ChatMembershipChanged", $"Mitgliedschaft für {MemberPortalAccess.DisplayName(member)} geändert.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildAdminRoomsAsync(organizationId, [room], cancellationToken))[0];
    }

    /// <summary>Entfernt ein Mitglied aus einem Gruppenchat.</summary>
    public async Task<bool> RemoveMembershipAsync(Guid organizationId, Guid actorId, Guid roomId, Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var room = await db.ChatRooms.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ChatRoomId == roomId, cancellationToken);
        if (room is null) return false;
        if (room.RoomType != "Group") throw new ArgumentException("Direktchats werden automatisch verwaltet.");
        var membership = await db.ChatMemberships.SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
            item.ChatRoomId == roomId && item.MemberId == memberId, cancellationToken);
        if (membership is null) return false;
        db.ChatMemberships.Remove(membership);
        AddAudit(organizationId, actorId, roomId, "ChatMembershipChanged", "Mitglied aus dem Gruppenchat entfernt.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Liefert alle Nachrichten eines Raums einschließlich ausgeblendeter Nachrichten für die Moderation.</summary>
    public async Task<IReadOnlyList<ChatMessageResponse>?> GetRoomMessagesAsync(Guid organizationId, Guid roomId, CancellationToken cancellationToken)
    {
        if (!await db.ChatRooms.AnyAsync(item => item.OrganizationId == organizationId && item.ChatRoomId == roomId, cancellationToken))
            return null;
        var messages = await db.ChatMessages.AsNoTracking().Where(item => item.OrganizationId == organizationId && item.ChatRoomId == roomId)
            .OrderBy(item => item.SentAt).ThenBy(item => item.ChatMessageId).ToListAsync(cancellationToken);
        return await BuildMessagesAsync(organizationId, messages, includeModerationDetails: true, cancellationToken);
    }

    /// <summary>Setzt Meldestatus oder Sichtbarkeit einer Chatnachricht und protokolliert die Moderation.</summary>
    public async Task<ChatMessageResponse?> ModerateMessageAsync(Guid organizationId, Guid actorId, Guid messageId, ChatModerationRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var message = await db.ChatMessages.SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.ChatMessageId == messageId, cancellationToken);
        if (message is null) return null;
        if (request.ReportStatus is not null)
        {
            var status = request.ReportStatus.Trim();
            if (status is not ("None" or "Reported" or "Resolved")) throw new ArgumentException("ReportStatus must be None, Reported, or Resolved.");
            message.ReportStatus = status;
        }
        if (request.IsHidden is { } hidden)
        {
            message.IsHidden = hidden;
            message.HiddenAt = hidden ? DateTimeOffset.UtcNow : null;
            message.HiddenBy = hidden ? actorId : null;
        }
        AddAudit(organizationId, actorId, messageId, "ChatMessageModerated", "Chatnachricht moderiert.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildMessagesAsync(organizationId, [message], includeModerationDetails: true, cancellationToken))[0];
    }

    /// <summary>Liefert dem Mitglied zugängliche Direkt- und Gruppenchats sowie beitretbare öffentliche Räume.</summary>
    public async Task<IReadOnlyList<MemberChatRoomResponse>> GetMemberRoomsAsync(Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var rooms = await db.ChatRooms.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId)
            .OrderBy(item => item.Name).ThenBy(item => item.ChatRoomId).ToListAsync(cancellationToken);
        var memberships = await db.ChatMemberships.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId &&
            item.MemberId == member.MemberId).ToListAsync(cancellationToken);
        var membershipMap = memberships.ToDictionary(item => item.ChatRoomId);
        var result = new List<MemberChatRoomResponse>();
        foreach (var room in rooms)
        {
            if (room.RoomType == "Direct")
            {
                if (!membershipMap.ContainsKey(room.ChatRoomId)) continue;
                result.Add(await ToMemberRoomAsync(account, room, membershipMap[room.ChatRoomId], true, false, groupIds, cancellationToken));
                continue;
            }
            if (room.GroupId is { } groupId && !groupIds.Contains(groupId)) continue;
            var joined = membershipMap.TryGetValue(room.ChatRoomId, out var membership);
            if (!joined && !room.IsPublic) continue;
            result.Add(await ToMemberRoomAsync(account, room, membership, joined, !joined && room.IsPublic, groupIds, cancellationToken));
        }
        return result;
    }

    /// <summary>Eröffnet oder liefert den eindeutigen Direktchat zwischen zwei aktiven Mitgliedern.</summary>
    public async Task<MemberChatRoomResponse> CreateOrGetDirectRoomAsync(Guid memberAccountId, Guid otherMemberId, CancellationToken cancellationToken)
    {
        // SQLite serialisiert damit die Suche und Anlage desselben Direktchats.
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        if (otherMemberId == Guid.Empty || otherMemberId == member.MemberId)
            throw new ArgumentException("Ein anderes aktives Mitglied ist erforderlich.");
        var other = await db.Members.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
            item.MemberId == otherMemberId && !item.IsDeleted && item.Status == "Active", cancellationToken)
            ?? throw new KeyNotFoundException("Das Mitglied wurde nicht gefunden.");
        var directRooms = await db.ChatRooms.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId &&
            item.RoomType == "Direct").ToListAsync(cancellationToken);
        var roomIds = directRooms.Select(item => item.ChatRoomId).ToArray();
        var memberships = roomIds.Length == 0 ? [] : await db.ChatMemberships.AsNoTracking()
            .Where(item => item.OrganizationId == account.OrganizationId && roomIds.Contains(item.ChatRoomId)).ToListAsync(cancellationToken);
        var existing = directRooms.FirstOrDefault(room => memberships.Count(item => item.ChatRoomId == room.ChatRoomId) == 2 &&
            memberships.Any(item => item.ChatRoomId == room.ChatRoomId && item.MemberId == member.MemberId) &&
            memberships.Any(item => item.ChatRoomId == room.ChatRoomId && item.MemberId == otherMemberId));
        if (existing is null)
        {
            existing = new ChatRoom
            {
                ChatRoomId = Guid.NewGuid(), OrganizationId = account.OrganizationId, Name = "",
                RoomType = "Direct", PostingPolicy = "AllMembers", ReactionPolicy = "Disabled", IsPublic = false
            };
            db.ChatRooms.Add(existing);
            db.ChatMemberships.AddRange(
                new ChatMembership { OrganizationId = account.OrganizationId, ChatRoomId = existing.ChatRoomId, MemberId = member.MemberId, JoinedAt = DateTimeOffset.UtcNow, Role = "Member" },
                new ChatMembership { OrganizationId = account.OrganizationId, ChatRoomId = existing.ChatRoomId, MemberId = otherMemberId, JoinedAt = DateTimeOffset.UtcNow, Role = "Member" });
            await db.SaveChangesAsync(cancellationToken);
        }
        var membership = await db.ChatMemberships.AsNoTracking().SingleAsync(item => item.OrganizationId == account.OrganizationId &&
            item.ChatRoomId == existing.ChatRoomId && item.MemberId == member.MemberId, cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return await ToMemberRoomAsync(account, existing, membership, true, false, groupIds, cancellationToken);
    }

    /// <summary>Lässt ein Mitglied einem öffentlichen Gruppenchat beitreten, sofern es berechtigt ist.</summary>
    public async Task<MemberChatRoomResponse> JoinRoomAsync(Guid memberAccountId, Guid roomId, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var room = await db.ChatRooms.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId && item.ChatRoomId == roomId, cancellationToken)
            ?? throw new KeyNotFoundException("Der Chatraum wurde nicht gefunden.");
        if (room.RoomType != "Group" || !room.IsPublic)
            throw new InvalidOperationException("Diesem Chatraum kann nicht selbst beigetreten werden.");
        if (room.GroupId is { } groupId && !groupIds.Contains(groupId))
            throw new KeyNotFoundException("Der Chatraum wurde nicht gefunden.");
        var membership = await db.ChatMemberships.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
            item.ChatRoomId == roomId && item.MemberId == member.MemberId, cancellationToken);
        if (membership is null)
        {
            membership = new ChatMembership
            {
                OrganizationId = account.OrganizationId, ChatRoomId = roomId, MemberId = member.MemberId,
                JoinedAt = DateTimeOffset.UtcNow, Role = "Member"
            };
            db.ChatMemberships.Add(membership);
            await db.SaveChangesAsync(cancellationToken);
        }
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return await ToMemberRoomAsync(account, room, membership, true, false, groupIds, cancellationToken);
    }

    /// <summary>Liefert einem Mitglied die sichtbaren, nicht ausgeblendeten Nachrichten eines zugänglichen Raums.</summary>
    public async Task<IReadOnlyList<ChatMessageResponse>> GetMemberMessagesAsync(Guid memberAccountId, Guid roomId, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        await EnsureMemberRoomAccessAsync(account, member, roomId, groupIds, cancellationToken);
        var messages = await db.ChatMessages.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId &&
            item.ChatRoomId == roomId && !item.IsHidden).OrderBy(item => item.SentAt).ThenBy(item => item.ChatMessageId)
            .ToListAsync(cancellationToken);
        return await BuildMessagesAsync(account.OrganizationId, messages, includeModerationDetails: false, cancellationToken);
    }

    /// <summary>Setzt den eigenen Lesestand auf eine gesehene Nachricht, ohne ihn jemals zurückzusetzen.</summary>
    public async Task MarkReadAsync(Guid memberAccountId, Guid roomId, ChatReadRequest request, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        await EnsureMemberRoomAccessAsync(account, member, roomId, groupIds, cancellationToken);
        var message = await db.ChatMessages.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
            item.ChatRoomId == roomId && item.ChatMessageId == request.ChatMessageId && !item.IsHidden, cancellationToken)
            ?? throw new KeyNotFoundException("Die Nachricht wurde nicht gefunden.");
        var membership = await db.ChatMemberships.SingleAsync(item => item.OrganizationId == account.OrganizationId &&
            item.ChatRoomId == roomId && item.MemberId == member.MemberId, cancellationToken);
        if (membership.LastReadAt >= message.SentAt) return;
        membership.LastReadAt = message.SentAt;
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Speichert eine Textnachricht eines Mitglieds im zugänglichen Raum.</summary>
    public async Task<ChatMessageResponse> SendMessageAsync(Guid memberAccountId, Guid roomId, ChatMessageRequest request, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var (room, membership) = await EnsureMemberRoomAccessAsync(account, member, roomId, groupIds, cancellationToken);
        if (!CanPost(room, membership)) throw new UnauthorizedAccessException("In diesem Raum dürfen Sie nicht schreiben.");
        if (request.AttachmentIds is { Count: > 0 })
            throw new ArgumentException("Anhänge werden in Stufe 13 nicht unterstützt.");
        var body = request.Body?.Trim() ?? "";
        if (body.Length == 0 || body.Length > 4000) throw new ArgumentException("Body is required and cannot exceed 4000 characters.");
        var message = new ChatMessage
        {
            ChatMessageId = Guid.NewGuid(), OrganizationId = account.OrganizationId, ChatRoomId = roomId,
            SenderId = member.MemberId, Body = body, SentAt = DateTimeOffset.UtcNow, AttachmentIds = "[]", ReportStatus = "None"
        };
        db.ChatMessages.Add(message);
        AddAudit(account.OrganizationId, null, message.ChatMessageId, "ChatMessageSent", "Chatnachricht gesendet.", actor: member.MemberId);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildMessagesAsync(account.OrganizationId, [message], includeModerationDetails: false, cancellationToken))[0];
    }

    /// <summary>Meldet eine Nachricht, ohne ihren Inhalt oder SentAt zu verändern.</summary>
    public async Task<ChatMessageResponse> ReportMessageAsync(Guid memberAccountId, Guid messageId, ChatReportRequest request, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var message = await db.ChatMessages.SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId && item.ChatMessageId == messageId, cancellationToken)
            ?? throw new KeyNotFoundException("Die Nachricht wurde nicht gefunden.");
        await EnsureMemberRoomAccessAsync(account, member, message.ChatRoomId, groupIds, cancellationToken);
        if (message.IsHidden) throw new KeyNotFoundException("Die Nachricht wurde nicht gefunden.");
        var reason = MemberPortalAccess.Normalize(request.Reason);
        if (reason?.Length > 1000) throw new ArgumentException("Reason cannot exceed 1000 characters.");
        if (message.ReportStatus == "None")
        {
            message.ReportStatus = "Reported";
            message.ReportedByMemberId = member.MemberId;
            message.ReportedAt = DateTimeOffset.UtcNow;
            message.ReportReason = reason;
            AddAudit(account.OrganizationId, null, messageId, "ChatMessageReported", "Chatnachricht gemeldet.", actor: member.MemberId);
            await db.SaveChangesAsync(cancellationToken);
        }
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await BuildMessagesAsync(account.OrganizationId, [message], includeModerationDetails: false, cancellationToken))[0];
    }

    /// <summary>Prüft Zugriff auf einen Raum und liefert Raum samt Mitgliedschaft.</summary>
    private async Task<(ChatRoom Room, ChatMembership Membership)> EnsureMemberRoomAccessAsync(
        MemberAccount account, Member member, Guid roomId, HashSet<Guid> groupIds, CancellationToken cancellationToken)
    {
        var room = await db.ChatRooms.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId && item.ChatRoomId == roomId, cancellationToken)
            ?? throw new KeyNotFoundException("Der Chatraum wurde nicht gefunden.");
        var membership = await db.ChatMemberships.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
            item.ChatRoomId == roomId && item.MemberId == member.MemberId, cancellationToken)
            ?? throw new KeyNotFoundException("Der Chatraum wurde nicht gefunden.");
        if (room.GroupId is { } groupId && !groupIds.Contains(groupId))
            throw new KeyNotFoundException("Der Chatraum wurde nicht gefunden.");
        return (room, membership);
    }

    /// <summary>Prüft, ob ein Mitglied in einem Raum schreiben darf.</summary>
    private static bool CanPost(ChatRoom room, ChatMembership membership) =>
        room.PostingPolicy == "AllMembers" || membership.Role == "RoomAdmin";

    /// <summary>Bildet die Mitgliederansicht eines Chatraums.</summary>
    private async Task<MemberChatRoomResponse> ToMemberRoomAsync(
        MemberAccount account, ChatRoom room, ChatMembership? membership, bool joined, bool canJoin,
        HashSet<Guid> groupIds, CancellationToken cancellationToken)
    {
        string? groupName = null;
        if (room.GroupId is { } groupId)
            groupName = await db.Groups.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId && item.GroupId == groupId)
                .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);
        var name = room.Name;
        if (room.RoomType == "Direct")
        {
            var otherId = await db.ChatMemberships.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId &&
                item.ChatRoomId == room.ChatRoomId && item.MemberId != account.MemberId).Select(item => (Guid?)item.MemberId)
                .FirstOrDefaultAsync(cancellationToken);
            if (otherId is { } id)
            {
                var other = await db.Members.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
                    item.MemberId == id, cancellationToken);
                name = other is null ? "Direktchat" : MemberPortalAccess.DisplayName(other);
            }
        }
        var latestMessage = joined
            ? await db.ChatMessages.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId &&
                    item.ChatRoomId == room.ChatRoomId && !item.IsHidden)
                .OrderByDescending(item => item.SentAt).ThenByDescending(item => item.ChatMessageId)
                .Select(item => new MemberChatPreviewResponse(
                    item.Body.Length > 100 ? item.Body.Substring(0, 100) + "…" : item.Body, item.SentAt))
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        var unreadCount = 0;
        if (joined && membership is not null)
        {
            var readUntil = membership.LastReadAt ?? membership.JoinedAt;
            unreadCount = await db.ChatMessages.CountAsync(item => item.OrganizationId == account.OrganizationId &&
                item.ChatRoomId == room.ChatRoomId && !item.IsHidden && item.SenderId != account.MemberId &&
                item.SentAt > readUntil, cancellationToken);
        }
        var memberCount = await db.ChatMemberships.CountAsync(item => item.OrganizationId == account.OrganizationId &&
            item.ChatRoomId == room.ChatRoomId, cancellationToken);
        return new MemberChatRoomResponse(room.ChatRoomId, name, room.RoomType, room.GroupId, groupName,
            room.IsPublic, joined, canJoin, joined && membership is not null && CanPost(room, membership), membership?.Role, latestMessage,
            unreadCount, memberCount);
    }

    /// <summary>Bildet administrative Chatraum-Antworten mit Mitgliedernamen.</summary>
    private async Task<IReadOnlyList<ChatRoomResponse>> BuildAdminRoomsAsync(
        Guid organizationId, IReadOnlyList<ChatRoom> rooms, CancellationToken cancellationToken)
    {
        if (rooms.Count == 0) return [];
        var roomIds = rooms.Select(item => item.ChatRoomId).ToArray();
        var memberships = await db.ChatMemberships.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            roomIds.Contains(item.ChatRoomId)).ToListAsync(cancellationToken);
        var memberIds = memberships.Select(item => item.MemberId).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            memberIds.Contains(item.MemberId)).ToListAsync(cancellationToken);
        var names = members.ToDictionary(item => item.MemberId, MemberPortalAccess.DisplayName);
        var groupIds = rooms.Where(item => item.GroupId is not null).Select(item => item.GroupId!.Value).Distinct().ToArray();
        var groups = await db.Groups.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            groupIds.Contains(item.GroupId)).ToDictionaryAsync(item => item.GroupId, item => item.Name, cancellationToken);
        return rooms.Select(room =>
        {
            var roomMembers = memberships.Where(item => item.ChatRoomId == room.ChatRoomId).Select(item =>
                new ChatMembershipResponse(item.MemberId, names.GetValueOrDefault(item.MemberId, "Unbekanntes Mitglied"),
                    item.Role, item.JoinedAt)).ToArray();
            var membersList = roomMembers.ToList();
            if (room.RoomType == "Direct")
            {
                var displayName = roomMembers.Length == 2
                    ? string.Join(" / ", roomMembers.Select(item => item.MemberName).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase))
                    : room.Name;
                return new ChatRoomResponse(room.ChatRoomId, displayName, room.RoomType, null, null,
                    room.PostingPolicy, room.IsPublic, membersList);
            }
            return new ChatRoomResponse(room.ChatRoomId, room.Name, room.RoomType, room.GroupId,
                room.GroupId is { } id ? groups.GetValueOrDefault(id) : null, room.PostingPolicy, room.IsPublic, membersList);
        }).ToArray();
    }

    /// <summary>Wandelt Nachrichten in API-Antworten mit Absender- und Meldernamen um.</summary>
    private async Task<IReadOnlyList<ChatMessageResponse>> BuildMessagesAsync(
        Guid organizationId, IReadOnlyList<ChatMessage> messages, bool includeModerationDetails, CancellationToken cancellationToken)
    {
        if (messages.Count == 0) return [];
        var memberIds = messages.Select(item => item.SenderId)
            .Concat(includeModerationDetails ? messages.Where(item => item.ReportedByMemberId is not null).Select(item => item.ReportedByMemberId!.Value) : [])
            .Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId && memberIds.Contains(item.MemberId))
            .ToListAsync(cancellationToken);
        var names = members.ToDictionary(item => item.MemberId, MemberPortalAccess.DisplayName);
        return messages.Select(item => new ChatMessageResponse(item.ChatMessageId, item.ChatRoomId, item.SenderId,
            names.GetValueOrDefault(item.SenderId, "Unbekanntes Mitglied"), item.Body, item.SentAt, item.ReportStatus,
            includeModerationDetails ? item.ReportedByMemberId : null,
            includeModerationDetails && item.ReportedByMemberId is { } reporter ? names.GetValueOrDefault(reporter) : null,
            includeModerationDetails ? item.ReportedAt : null,
            includeModerationDetails ? item.ReportReason : null,
            item.IsHidden)).ToArray();
    }

    /// <summary>Validiert und normalisiert die Felder eines Gruppenchats.</summary>
    private async Task<(string Name, Guid? GroupId, bool IsPublic, string PostingPolicy)> ValidateGroupRoomAsync(
        Guid organizationId, ChatRoomRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > 200) throw new ArgumentException("Name is required and cannot exceed 200 characters.");
        Guid? groupId = request.GroupId == Guid.Empty ? null : request.GroupId;
        if (groupId is { } group && !await db.Groups.AnyAsync(item => item.OrganizationId == organizationId &&
            item.GroupId == group && !item.IsDeleted, cancellationToken))
            throw new ArgumentException("Die ausgewählte Gruppe ist nicht verfügbar.");
        var postingPolicy = string.IsNullOrWhiteSpace(request.PostingPolicy) ? "AllMembers" : request.PostingPolicy.Trim();
        if (postingPolicy is not ("AllMembers" or "RoomAdminsOnly"))
            throw new ArgumentException("PostingPolicy must be AllMembers or RoomAdminsOnly.");
        return (name, groupId, request.IsPublic ?? false, postingPolicy);
    }

    /// <summary>Lädt Konto, aktives Mitglied und aktuelle Gruppen.</summary>
    private async Task<(MemberAccount Account, Member Member, HashSet<Guid> GroupIds)> LoadMemberContextAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await MemberPortalAccess.LoadAccountAsync(db, memberAccountId, cancellationToken);
        var member = await MemberPortalAccess.LoadActiveMemberAsync(db, account, cancellationToken);
        var groups = await MemberPortalAccess.ActiveGroupIdsAsync(db, account.OrganizationId, account.MemberId, cancellationToken);
        return (account, member, groups);
    }

    /// <summary>Protokolliert eine Chatverwaltungs- oder Moderationsaktion.</summary>
    private void AddAudit(Guid organizationId, Guid? actorAdminId, Guid entityId, string action, string summary, Guid? actor = null)
    {
        if (actorAdminId is null && actor is null) return;
        if (actorAdminId is { } adminId)
            db.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = adminId,
                EntityType = "ChatRoom", EntityId = entityId, Action = action, OccurredAt = DateTimeOffset.UtcNow,
                ChangeSummary = summary
            });
    }
}
