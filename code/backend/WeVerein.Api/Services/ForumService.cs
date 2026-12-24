using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Stellt das Mitgliederforum für den persönlichen Mitgliederbereich bereit.</summary>
public interface IForumService
{
    Task<IReadOnlyList<ForumThreadResponse>> GetThreadsAsync(Guid memberAccountId, CancellationToken cancellationToken);
    Task<ForumThreadResponse> CreateThreadAsync(Guid memberAccountId, ForumThreadRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<GroupOptionResponse>> GetMemberGroupsAsync(Guid memberAccountId, CancellationToken cancellationToken);
    Task<ForumThreadResponse?> UpdateStatusAsync(Guid memberAccountId, Guid threadId, ForumThreadStatusRequest request, CancellationToken cancellationToken);
    Task<ForumPostResponse> AddPostAsync(Guid memberAccountId, Guid threadId, ForumPostRequest request, CancellationToken cancellationToken);
}

/// <summary>Implementiert Foren mit Sichtbarkeit nach Mitgliedern/Gruppen und unveränderlichen Beiträgen.</summary>
public sealed class ForumService(WeVereinDbContext db) : IForumService
{
    /// <summary>Liefert alle für das Mitglied sichtbaren Themen samt Beiträgen.</summary>
    public async Task<IReadOnlyList<ForumThreadResponse>> GetThreadsAsync(Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadContextAsync(memberAccountId, cancellationToken);
        var threads = await db.ForumThreads.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId)
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.ForumThreadId).ToListAsync(cancellationToken);
        var visible = threads.Where(item => IsVisible(item, groupIds)).ToArray();
        return await BuildThreadResponsesAsync(account.OrganizationId, visible, member.MemberId, groupIds, cancellationToken);
    }

    /// <summary>Eröffnet ein neues Thema mit geprüfter Sichtbarkeit.</summary>
    public async Task<ForumThreadResponse> CreateThreadAsync(Guid memberAccountId, ForumThreadRequest request, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadContextAsync(memberAccountId, cancellationToken);
        var title = request.Title?.Trim() ?? "";
        if (title.Length == 0 || title.Length > 200) throw new ArgumentException("Title is required and cannot exceed 200 characters.");
        var openingPost = request.OpeningPost is null ? null : ValidatePostBody(request.OpeningPost);
        var visibility = request.Visibility?.Trim() ?? "";
        if (visibility is not ("AllMembers" or "Group")) throw new ArgumentException("Visibility must be AllMembers or Group.");
        var targetGroupIds = visibility == "Group"
            ? (request.TargetGroupIds ?? []).Where(id => id != Guid.Empty).Distinct().ToArray() : [];
        if (visibility == "Group")
        {
            if (targetGroupIds.Length == 0) throw new ArgumentException("Group visibility requires at least one target group.");
            var valid = await db.Groups.CountAsync(group => group.OrganizationId == account.OrganizationId &&
                !group.IsDeleted && targetGroupIds.Contains(group.GroupId), cancellationToken);
            if (valid != targetGroupIds.Length) throw new ArgumentException("One or more target groups are not available in this organization.");
        }
        var thread = new ForumThread
        {
            ForumThreadId = Guid.NewGuid(), OrganizationId = account.OrganizationId, Title = title,
            CreatedBy = member.MemberId, CreatedAt = DateTimeOffset.UtcNow, Visibility = visibility,
            TargetGroupIds = JsonSerializer.Serialize(targetGroupIds), Status = "Open"
        };
        db.ForumThreads.Add(thread);
        if (openingPost is not null)
        {
            // Die geteilte Kennung markiert den Eröffnungsbeitrag ohne Änderung des Datenbankschemas.
            db.ForumPosts.Add(new ForumPost
            {
                ForumPostId = thread.ForumThreadId, ForumThreadId = thread.ForumThreadId,
                OrganizationId = account.OrganizationId, AuthorId = member.MemberId,
                Body = openingPost, CreatedAt = thread.CreatedAt
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        return (await BuildThreadResponsesAsync(account.OrganizationId, [thread], member.MemberId, groupIds, cancellationToken))[0];
    }

    /// <summary>Liefert die aktuellen Gruppen des Mitglieds für die Auswahl der Forumssichtbarkeit.</summary>
    public async Task<IReadOnlyList<GroupOptionResponse>> GetMemberGroupsAsync(Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, _, groupIds) = await LoadContextAsync(memberAccountId, cancellationToken);
        if (groupIds.Count == 0) return [];
        return await db.Groups.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId &&
            !item.IsDeleted && groupIds.Contains(item.GroupId)).OrderBy(item => item.Name)
            .Select(item => new GroupOptionResponse(item.GroupId, item.Name)).ToListAsync(cancellationToken);
    }

    /// <summary>Schließt oder öffnet ein eigenes Thema; andere Mitglieder dürfen den Status nicht ändern.</summary>
    public async Task<ForumThreadResponse?> UpdateStatusAsync(Guid memberAccountId, Guid threadId, ForumThreadStatusRequest request, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadContextAsync(memberAccountId, cancellationToken);
        var thread = await db.ForumThreads.SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId && item.ForumThreadId == threadId, cancellationToken);
        if (thread is null || !IsVisible(thread, groupIds)) return null;
        if (thread.CreatedBy != member.MemberId) throw new UnauthorizedAccessException("Nur der Ersteller kann den Themenstatus ändern.");
        var status = request.Status?.Trim() ?? "";
        if (status is not ("Open" or "Closed")) throw new ArgumentException("Status must be Open or Closed.");
        if (thread.Status != status)
        {
            thread.Status = status;
            var adminId = await FirstAdministratorIdAsync(account.OrganizationId, cancellationToken);
            if (adminId != Guid.Empty)
                db.AuditEntries.Add(new AuditEntry
                {
                    AuditEntryId = Guid.NewGuid(), OrganizationId = account.OrganizationId,
                    AdministratorId = adminId, EntityType = "ForumThread", EntityId = thread.ForumThreadId,
                    Action = status == "Closed" ? "ForumThreadClosed" : "ForumThreadReopened",
                    OccurredAt = DateTimeOffset.UtcNow,
                    ChangeSummary = status == "Closed" ? "Forumsthema geschlossen." : "Forumsthema wieder geöffnet."
                });
            await db.SaveChangesAsync(cancellationToken);
        }
        return (await BuildThreadResponsesAsync(account.OrganizationId, [thread], member.MemberId, groupIds, cancellationToken))[0];
    }

    /// <summary>Fügt einem sichtbaren, offenen Thema einen unveränderlichen Beitrag hinzu.</summary>
    public async Task<ForumPostResponse> AddPostAsync(Guid memberAccountId, Guid threadId, ForumPostRequest request, CancellationToken cancellationToken)
    {
        // Schließen und Antworten dürfen nicht zwischen der Statusprüfung und dem Speichern überholen.
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var (account, member, groupIds) = await LoadContextAsync(memberAccountId, cancellationToken);
        var thread = await db.ForumThreads.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.ForumThreadId == threadId, cancellationToken);
        if (thread is null || !IsVisible(thread, groupIds)) throw new KeyNotFoundException("Das Forumsthema wurde nicht gefunden.");
        if (thread.Status == "Closed") throw new InvalidOperationException("Das Forumsthema ist geschlossen.");
        var body = ValidatePostBody(request.Body);
        var post = new ForumPost
        {
            ForumPostId = Guid.NewGuid(), OrganizationId = account.OrganizationId, ForumThreadId = threadId,
            AuthorId = member.MemberId, Body = body, CreatedAt = DateTimeOffset.UtcNow
        };
        db.ForumPosts.Add(post);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new ForumPostResponse(post.ForumPostId, threadId, member.MemberId, MemberPortalAccess.DisplayName(member), post.Body, post.CreatedAt);
    }

    /// <summary>Lädt Konto, aktives Mitglied und Gruppen des Mitglieds.</summary>
    private async Task<(MemberAccount Account, Member Member, HashSet<Guid> GroupIds)> LoadContextAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await MemberPortalAccess.LoadAccountAsync(db, memberAccountId, cancellationToken);
        var member = await MemberPortalAccess.LoadActiveMemberAsync(db, account, cancellationToken);
        var groups = await MemberPortalAccess.ActiveGroupIdsAsync(db, account.OrganizationId, account.MemberId, cancellationToken);
        return (account, member, groups);
    }

    /// <summary>Bildet die Thread-Antworten samt Autorennamen und Beiträgen.</summary>
    private async Task<IReadOnlyList<ForumThreadResponse>> BuildThreadResponsesAsync(
        Guid organizationId, IReadOnlyList<ForumThread> threads, Guid currentMemberId, HashSet<Guid> groupIds,
        CancellationToken cancellationToken)
    {
        if (threads.Count == 0) return [];
        var threadIds = threads.Select(item => item.ForumThreadId).ToArray();
        var posts = await db.ForumPosts.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            threadIds.Contains(item.ForumThreadId)).OrderBy(item => item.CreatedAt).ThenBy(item => item.ForumPostId)
            .ToListAsync(cancellationToken);
        var memberIds = threads.Select(item => item.CreatedBy).Concat(posts.Select(item => item.AuthorId)).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            memberIds.Contains(item.MemberId)).ToListAsync(cancellationToken);
        var names = members.ToDictionary(item => item.MemberId, MemberPortalAccess.DisplayName);
        return threads.Select(thread => new ForumThreadResponse(thread.ForumThreadId, thread.Title, thread.CreatedBy,
            names.GetValueOrDefault(thread.CreatedBy, "Unbekanntes Mitglied"), thread.CreatedAt, thread.Visibility,
            ReadGroupIds(thread.TargetGroupIds).Where(groupIds.Contains).ToArray(), thread.Status, thread.CreatedBy == currentMemberId,
            posts.Where(item => item.ForumThreadId == thread.ForumThreadId).Select(item => new ForumPostResponse(
                item.ForumPostId, item.ForumThreadId, item.AuthorId, names.GetValueOrDefault(item.AuthorId, "Unbekanntes Mitglied"),
                item.Body, item.CreatedAt, item.ForumPostId == thread.ForumThreadId)).ToArray())).ToArray();
    }

    /// <summary>Prüft Eröffnungsbeiträge und Antworten nach denselben Textregeln.</summary>
    private static string ValidatePostBody(string? value)
    {
        var body = value?.Trim() ?? "";
        if (body.Length == 0 || body.Length > 4000)
            throw new ArgumentException("Der Beitrag muss zwischen 1 und 4.000 Zeichen enthalten.");
        return body;
    }

    /// <summary>Prüft die Sichtbarkeit eines Themas gegen die aktuellen Gruppen.</summary>
    private static bool IsVisible(ForumThread thread, HashSet<Guid> groupIds) =>
        MemberPortalAccess.IsVisible(thread.Visibility, ReadGroupIds(thread.TargetGroupIds), groupIds);

    /// <summary>Liest gespeicherte Gruppenkennungen defensiv.</summary>
    private static IReadOnlyList<Guid> ReadGroupIds(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try { return JsonSerializer.Deserialize<Guid[]>(value) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Ermittelt das erste Administrationskonto der Organisation für die Protokollierung.</summary>
    private async Task<Guid> FirstAdministratorIdAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Id).Select(item => item.Id).FirstOrDefaultAsync(cancellationToken);
}
