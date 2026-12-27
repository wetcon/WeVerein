using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Abstimmungen, Chats, Moderation, Forum, Zahlungshistorie und Videomeeting-Verweise.</summary>
public sealed class Stage13Tests
{
    /// <summary>Prüft Zeitfenster, Sichtbarkeit, einmalige Stimmabgabe und getrennte Ergebnisse je Abstimmung.</summary>
    [Fact]
    public async Task PollsEnforceEligibilityTimeWindowSingleVoteAndResults()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var memberA = Guid.NewGuid(); var accountA = Guid.NewGuid();
        var memberB = Guid.NewGuid(); var accountB = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin", Email = "admin@example.invalid", Status = "Active" });
        SeedMember(db, organizationId, memberA, "Ada", "Lovelace");
        SeedMember(db, organizationId, memberB, "Grace", "Hopper");
        db.MemberAccounts.AddRange(
            new MemberAccount { MemberAccountId = accountA, OrganizationId = organizationId, MemberId = memberA, Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID", VerifiedAt = DateTimeOffset.UtcNow },
            new MemberAccount { MemberAccountId = accountB, OrganizationId = organizationId, MemberId = memberB, Email = "grace@example.invalid", NormalizedEmail = "GRACE@EXAMPLE.INVALID", VerifiedAt = DateTimeOffset.UtcNow });
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Vorstand" });
        db.GroupAssignments.Add(new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberA });
        await db.SaveChangesAsync();
        var service = new PollService(db);
        var now = DateTimeOffset.UtcNow;
        var created = await service.CreatePollAsync(organizationId, actorId, new PollRequest
        {
            Title = "Trainingszeiten", SelectionMode = "Single", Visibility = "Group", TargetGroupIds = [groupId],
            OpensAt = now.AddMinutes(-1), ClosesAt = now.AddHours(1), ResultVisibility = "AfterClose", IsAnonymous = true,
            Options = ["Montag", "Donnerstag"]
        }, CancellationToken.None);
        Assert.Equal("Open", created.Status);
        var pollsA = await service.GetMemberPollsAsync(accountA, CancellationToken.None);
        var pollA = Assert.Single(pollsA);
        Assert.Null(pollA.Results);
        Assert.Empty(await service.GetMemberPollsAsync(accountB, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.VoteAsync(accountB, created.PollId,
            new PollVoteRequest { OptionIds = [created.Options[0].PollOptionId] }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.VoteAsync(accountA, created.PollId,
            new PollVoteRequest { OptionIds = created.Options.Select(item => item.PollOptionId).ToArray() }, CancellationToken.None));
        var voted = await service.VoteAsync(accountA, created.PollId,
            new PollVoteRequest { OptionIds = [created.Options[0].PollOptionId] }, CancellationToken.None);
        Assert.True(voted.HasVoted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.VoteAsync(accountA, created.PollId,
            new PollVoteRequest { OptionIds = [created.Options[1].PollOptionId] }, CancellationToken.None));

        var second = await service.CreatePollAsync(organizationId, actorId, new PollRequest
        {
            Title = "Vereinsfest", SelectionMode = "Single", Visibility = "AllMembers",
            OpensAt = now.AddMinutes(-1), ClosesAt = now.AddHours(1), ResultVisibility = "Always", Options = ["Ja", "Nein"]
        }, CancellationToken.None);
        var beforeVote = (await service.GetMemberPollsAsync(accountA, CancellationToken.None)).Single(item => item.PollId == second.PollId);
        Assert.False(beforeVote.HasVoted);
        Assert.Empty(beforeVote.MyOptionIds);
        Assert.Equal(0, beforeVote.TotalVotes);
        Assert.All(beforeVote.Results!, option => Assert.Equal(0, option.Votes));

        var yes = second.Options[0].PollOptionId;
        var no = second.Options[1].PollOptionId;
        await service.VoteAsync(accountB, second.PollId, new PollVoteRequest { OptionIds = [no] }, CancellationToken.None);
        var afterOtherVote = (await service.GetMemberPollsAsync(accountA, CancellationToken.None)).Single(item => item.PollId == second.PollId);
        Assert.False(afterOtherVote.HasVoted);
        Assert.Equal(1, afterOtherVote.TotalVotes);
        Assert.Equal(100m, Assert.Single(afterOtherVote.Results!, option => option.PollOptionId == no).Percent);
        await service.VoteAsync(accountA, second.PollId, new PollVoteRequest { OptionIds = [yes] }, CancellationToken.None);

        var refreshed = await service.GetMemberPollsAsync(accountA, CancellationToken.None);
        var refreshedFirst = Assert.Single(refreshed, item => item.PollId == created.PollId);
        Assert.Equal(created.Options[0].PollOptionId, Assert.Single(refreshedFirst.MyOptionIds));
        Assert.Equal(1, refreshedFirst.TotalVotes);
        var refreshedSecond = Assert.Single(refreshed, item => item.PollId == second.PollId);
        Assert.True(refreshedSecond.HasVoted);
        Assert.Equal(yes, Assert.Single(refreshedSecond.MyOptionIds));
        Assert.Equal(2, refreshedSecond.TotalVotes);
        Assert.All(refreshedSecond.Results!, option => Assert.Equal(50m, option.Percent));

        var adminView = await service.GetPollAsync(organizationId, actorId, created.PollId, CancellationToken.None);
        Assert.Equal(1, adminView!.TotalVotes);
        Assert.Equal(1, adminView.Results[0].Votes);
        Assert.Equal(100m, adminView.Results[0].Percent);
        Assert.Empty(adminView.Voters);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdatePollAsync(organizationId, actorId, created.PollId,
            new PollRequest { Title = "Neu", SelectionMode = "Single", Visibility = "AllMembers", OpensAt = now, ClosesAt = now.AddHours(2), ResultVisibility = "Always", Options = ["A", "B"] }, CancellationToken.None));
        var past = await service.CreatePollAsync(organizationId, actorId, new PollRequest
        {
            Title = "Abgeschlossen", SelectionMode = "Multiple", Visibility = "AllMembers",
            OpensAt = now.AddHours(-2), ClosesAt = now.AddHours(-1), ResultVisibility = "AfterClose", IsAnonymous = false,
            Options = ["A", "B"]
        }, CancellationToken.None);
        Assert.Equal("Closed", past.Status);
        Assert.NotNull((await service.GetMemberPollsAsync(accountA, CancellationToken.None)).Single(item => item.PollId == past.PollId).Results);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.VoteAsync(accountA, past.PollId,
            new PollVoteRequest { OptionIds = [past.Options[0].PollOptionId] }, CancellationToken.None));
    }

    /// <summary>Prüft bestätigtes Löschen samt Stimmen, Organisationsgrenze und Protokollierung.</summary>
    [Fact]
    public async Task PollsCanBeDeletedAfterConfirmationWithOptionsAndVotes()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var actorId = Guid.NewGuid();
        var memberId = Guid.NewGuid(); var accountId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        SeedOrganization(db, organizationId);
        SeedOrganization(db, Guid.NewGuid());
        db.Users.Add(new Administrator { Id = actorId, OrganizationId = organizationId, UserName = "admin", Email = "admin@example.invalid", Status = "Active" });
        SeedMember(db, organizationId, memberId, "Ada", "Lovelace");
        db.MemberAccounts.Add(new MemberAccount { MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId, Email = "ada@example.invalid", NormalizedEmail = "ADA@EXAMPLE.INVALID", VerifiedAt = now });
        await db.SaveChangesAsync();
        var service = new PollService(db);
        var created = await service.CreatePollAsync(organizationId, actorId, new PollRequest
        {
            Title = "Winterfest", SelectionMode = "Single", Visibility = "AllMembers",
            OpensAt = now.AddMinutes(-1), ClosesAt = now.AddHours(1), ResultVisibility = "Always", Options = ["Ja", "Nein"]
        }, CancellationToken.None);
        await service.VoteAsync(accountId, created.PollId, new PollVoteRequest { OptionIds = [created.Options[0].PollOptionId] }, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(() => service.DeletePollAsync(organizationId, actorId, created.PollId, false, CancellationToken.None));
        Assert.NotNull(await service.GetPollAsync(organizationId, actorId, created.PollId, CancellationToken.None));
        Assert.False(await service.DeletePollAsync(Guid.NewGuid(), actorId, created.PollId, true, CancellationToken.None));
        Assert.False(await service.DeletePollAsync(organizationId, actorId, Guid.NewGuid(), true, CancellationToken.None));
        Assert.True(await service.DeletePollAsync(organizationId, actorId, created.PollId, true, CancellationToken.None));

        Assert.Empty(await db.Polls.ToListAsync());
        Assert.Empty(await db.PollOptions.ToListAsync());
        Assert.Empty(await db.PollVotes.ToListAsync());
        Assert.Empty(await service.GetMemberPollsAsync(accountId, CancellationToken.None));
        Assert.Null(await service.GetPollAsync(organizationId, actorId, created.PollId, CancellationToken.None));
        var audit = Assert.Single(await db.AuditEntries.Where(item => item.Action == "PollDeleted").ToListAsync());
        Assert.Equal((organizationId, actorId, created.PollId), (audit.OrganizationId, audit.AdministratorId, audit.EntityId));
    }

    /// <summary>Prüft Direkt- und Gruppenchats, Gruppenbindung, Lesestand, Meldung und Moderation.</summary>
    [Fact]
    public async Task ChatEnforcesRoomAccessPoliciesReportsAndModeration()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var adminId = Guid.NewGuid();
        var memberA = Guid.NewGuid(); var accountA = Guid.NewGuid();
        var memberB = Guid.NewGuid(); var accountB = Guid.NewGuid();
        var outsider = Guid.NewGuid(); var outsiderAccount = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        db.Users.Add(new Administrator { Id = adminId, OrganizationId = organizationId, UserName = "admin", Email = "admin@example.invalid", Status = "Active" });
        SeedMember(db, organizationId, memberA, "Ada", "Lovelace");
        SeedMember(db, organizationId, memberB, "Grace", "Hopper");
        SeedMember(db, organizationId, outsider, "Linus", "Torvalds");
        db.MemberAccounts.AddRange(
            new MemberAccount { MemberAccountId = accountA, OrganizationId = organizationId, MemberId = memberA, Email = "a@x.invalid", NormalizedEmail = "A@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow },
            new MemberAccount { MemberAccountId = accountB, OrganizationId = organizationId, MemberId = memberB, Email = "b@x.invalid", NormalizedEmail = "B@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow },
            new MemberAccount { MemberAccountId = outsiderAccount, OrganizationId = organizationId, MemberId = outsider, Email = "c@x.invalid", NormalizedEmail = "C@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow });
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Vorstand" });
        db.GroupAssignments.AddRange(
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberA },
            new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberB });
        await db.SaveChangesAsync();
        var service = new ChatService(db);
        var room = await service.CreateGroupRoomAsync(organizationId, adminId, new ChatRoomRequest
        {
            Name = "Vorstand intern", GroupId = groupId, IsPublic = true, PostingPolicy = "AllMembers"
        }, CancellationToken.None);
        await service.AddMembershipAsync(organizationId, adminId, room.ChatRoomId, new ChatMembershipRequest { MemberId = memberA, Role = "Member" }, CancellationToken.None);
        await service.AddMembershipAsync(organizationId, adminId, room.ChatRoomId, new ChatMembershipRequest { MemberId = memberB, Role = "RoomAdmin" }, CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(() => service.AddMembershipAsync(organizationId, adminId, room.ChatRoomId,
            new ChatMembershipRequest { MemberId = outsider, Role = "Member" }, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.JoinRoomAsync(outsiderAccount, room.ChatRoomId, CancellationToken.None));
        var direct = await service.CreateOrGetDirectRoomAsync(accountA, memberB, CancellationToken.None);
        Assert.Equal("Direct", direct.RoomType);
        Assert.Equal("Grace Hopper", direct.Name);
        var sameDirect = await service.CreateOrGetDirectRoomAsync(accountA, memberB, CancellationToken.None);
        Assert.Equal(direct.ChatRoomId, sameDirect.ChatRoomId);
        var message = await service.SendMessageAsync(accountA, room.ChatRoomId, new ChatMessageRequest { Body = "Hallo" }, CancellationToken.None);
        Assert.Equal("Ada Lovelace", message.SenderName);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SendMessageAsync(accountA, room.ChatRoomId,
            new ChatMessageRequest { Body = "Mit Anhang", AttachmentIds = [Guid.NewGuid()] }, CancellationToken.None));
        await service.UpdateGroupRoomAsync(organizationId, adminId, room.ChatRoomId, new ChatRoomRequest
        {
            Name = "Nur Admins", PostingPolicy = "RoomAdminsOnly"
        }, CancellationToken.None);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SendMessageAsync(accountA, room.ChatRoomId,
            new ChatMessageRequest { Body = "Darf nicht" }, CancellationToken.None));
        await service.SendMessageAsync(accountB, room.ChatRoomId, new ChatMessageRequest { Body = "Adminnachricht" }, CancellationToken.None);
        var reported = await service.ReportMessageAsync(accountA, message.ChatMessageId, new ChatReportRequest { Reason = "Unpassend" }, CancellationToken.None);
        Assert.Equal("Reported", reported.ReportStatus);
        Assert.Equal("Hallo", (await db.ChatMessages.AsNoTracking().SingleAsync(item => item.ChatMessageId == message.ChatMessageId)).Body);
        var adminMessages = await service.GetRoomMessagesAsync(organizationId, room.ChatRoomId, CancellationToken.None);
        Assert.Contains(adminMessages!, item => item.ReportStatus == "Reported" && item.ReportReason == "Unpassend");
        var moderated = await service.ModerateMessageAsync(organizationId, adminId, message.ChatMessageId,
            new ChatModerationRequest { ReportStatus = "Resolved", IsHidden = true }, CancellationToken.None);
        Assert.True(moderated!.IsHidden);
        Assert.Equal("Resolved", moderated.ReportStatus);
        var memberMessages = await service.GetMemberMessagesAsync(accountA, room.ChatRoomId, CancellationToken.None);
        Assert.DoesNotContain(memberMessages, item => item.ChatMessageId == message.ChatMessageId);
        var joinedRooms = await service.GetMemberRoomsAsync(accountA, CancellationToken.None);
        Assert.Equal("Adminnachricht", Assert.Single(joinedRooms, item => item.ChatRoomId == room.ChatRoomId).LatestMessage?.Body);
        Assert.Null(Assert.Single(joinedRooms, item => item.ChatRoomId == direct.ChatRoomId).LatestMessage);
        var unreadRoom = Assert.Single(joinedRooms, item => item.ChatRoomId == room.ChatRoomId);
        Assert.Equal(1, unreadRoom.UnreadCount);
        Assert.Equal(2, unreadRoom.MemberCount);
        Assert.Equal(0, Assert.Single(await service.GetMemberRoomsAsync(accountB, CancellationToken.None), item => item.ChatRoomId == room.ChatRoomId).UnreadCount);
        var firstUnread = Assert.Single(memberMessages);
        await service.SendMessageAsync(accountB, room.ChatRoomId, new ChatMessageRequest { Body = "Nachtrag" }, CancellationToken.None);
        await service.MarkReadAsync(accountA, room.ChatRoomId, new ChatReadRequest { ChatMessageId = firstUnread.ChatMessageId }, CancellationToken.None);
        Assert.Equal(1, Assert.Single(await service.GetMemberRoomsAsync(accountA, CancellationToken.None), item => item.ChatRoomId == room.ChatRoomId).UnreadCount);
        var newest = (await service.GetMemberMessagesAsync(accountA, room.ChatRoomId, CancellationToken.None))[^1];
        await service.MarkReadAsync(accountA, room.ChatRoomId, new ChatReadRequest { ChatMessageId = newest.ChatMessageId }, CancellationToken.None);
        await service.MarkReadAsync(accountA, room.ChatRoomId, new ChatReadRequest { ChatMessageId = firstUnread.ChatMessageId }, CancellationToken.None);
        Assert.Equal(0, Assert.Single(await service.GetMemberRoomsAsync(accountA, CancellationToken.None), item => item.ChatRoomId == room.ChatRoomId).UnreadCount);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.MarkReadAsync(outsiderAccount, room.ChatRoomId,
            new ChatReadRequest { ChatMessageId = newest.ChatMessageId }, CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.MarkReadAsync(accountA, room.ChatRoomId,
            new ChatReadRequest { ChatMessageId = message.ChatMessageId }, CancellationToken.None));
        await service.RemoveMembershipAsync(organizationId, adminId, room.ChatRoomId, memberA, CancellationToken.None);
        var joinable = Assert.Single(await service.GetMemberRoomsAsync(accountA, CancellationToken.None), item => item.ChatRoomId == room.ChatRoomId);
        Assert.True(joinable.CanJoin);
        Assert.Null(joinable.LatestMessage);
    }

    /// <summary>Prüft bestätigtes Löschen von Gruppenchats samt Mitgliedschaften, Nachrichten, Protokollierung und Schutz für Direktchats.</summary>
    [Fact]
    public async Task ChatRoomsCanBeDeletedAfterConfirmationWithMembershipsAndMessages()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var adminId = Guid.NewGuid();
        var memberA = Guid.NewGuid(); var accountA = Guid.NewGuid();
        var memberB = Guid.NewGuid(); var accountB = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        db.Users.Add(new Administrator { Id = adminId, OrganizationId = organizationId, UserName = "admin", Email = "admin@example.invalid", Status = "Active" });
        SeedMember(db, organizationId, memberA, "Ada", "Lovelace");
        SeedMember(db, organizationId, memberB, "Grace", "Hopper");
        db.MemberAccounts.AddRange(
            new MemberAccount { MemberAccountId = accountA, OrganizationId = organizationId, MemberId = memberA, Email = "a@x.invalid", NormalizedEmail = "A@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow },
            new MemberAccount { MemberAccountId = accountB, OrganizationId = organizationId, MemberId = memberB, Email = "b@x.invalid", NormalizedEmail = "B@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var service = new ChatService(db);
        var room = await service.CreateGroupRoomAsync(organizationId, adminId, new ChatRoomRequest
        {
            Name = "Vorstand intern", IsPublic = false, PostingPolicy = "AllMembers"
        }, CancellationToken.None);
        await service.AddMembershipAsync(organizationId, adminId, room.ChatRoomId, new ChatMembershipRequest { MemberId = memberA, Role = "Member" }, CancellationToken.None);
        await service.AddMembershipAsync(organizationId, adminId, room.ChatRoomId, new ChatMembershipRequest { MemberId = memberB, Role = "RoomAdmin" }, CancellationToken.None);
        await service.SendMessageAsync(accountA, room.ChatRoomId, new ChatMessageRequest { Body = "Hallo" }, CancellationToken.None);
        var direct = await service.CreateOrGetDirectRoomAsync(accountA, memberB, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteGroupRoomAsync(organizationId, adminId, room.ChatRoomId, false, CancellationToken.None));
        Assert.True(await db.ChatRooms.AnyAsync(item => item.ChatRoomId == room.ChatRoomId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteGroupRoomAsync(organizationId, adminId, direct.ChatRoomId, true, CancellationToken.None));
        Assert.False(await service.DeleteGroupRoomAsync(organizationId, adminId, Guid.NewGuid(), true, CancellationToken.None));
        Assert.True(await service.DeleteGroupRoomAsync(organizationId, adminId, room.ChatRoomId, true, CancellationToken.None));

        Assert.False(await db.ChatRooms.AnyAsync(item => item.ChatRoomId == room.ChatRoomId));
        Assert.Empty(await db.ChatMemberships.Where(item => item.ChatRoomId == room.ChatRoomId).ToListAsync());
        Assert.Empty(await db.ChatMessages.Where(item => item.ChatRoomId == room.ChatRoomId).ToListAsync());
        var audit = Assert.Single(await db.AuditEntries.Where(item => item.Action == "ChatRoomDeleted").ToListAsync());
        Assert.Equal((organizationId, adminId, room.ChatRoomId), (audit.OrganizationId, audit.AdministratorId, audit.EntityId));
        Assert.Contains(await service.GetRoomsAsync(organizationId, adminId, CancellationToken.None), item => item.ChatRoomId == direct.ChatRoomId);
        Assert.DoesNotContain(await service.GetMemberRoomsAsync(accountA, CancellationToken.None), item => item.ChatRoomId == room.ChatRoomId);
    }

    /// <summary>Prüft Forumssichtbarkeit nach Gruppe, unveränderliche Beiträge und Schließen durch den Ersteller.</summary>
    [Fact]
    public async Task ForumEnforcesVisibilityImmutablePostsAndAuthorStatusChange()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var adminId = Guid.NewGuid();
        var memberA = Guid.NewGuid(); var accountA = Guid.NewGuid();
        var memberB = Guid.NewGuid(); var accountB = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        db.Users.Add(new Administrator { Id = adminId, OrganizationId = organizationId, UserName = "admin", Email = "admin@example.invalid", Status = "Active" });
        SeedMember(db, organizationId, memberA, "Ada", "Lovelace");
        SeedMember(db, organizationId, memberB, "Grace", "Hopper");
        db.MemberAccounts.AddRange(
            new MemberAccount { MemberAccountId = accountA, OrganizationId = organizationId, MemberId = memberA, Email = "a@x.invalid", NormalizedEmail = "A@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow },
            new MemberAccount { MemberAccountId = accountB, OrganizationId = organizationId, MemberId = memberB, Email = "b@x.invalid", NormalizedEmail = "B@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow });
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Vorstand" });
        db.GroupAssignments.Add(new GroupAssignment { GroupAssignmentId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberA });
        await db.SaveChangesAsync();
        var service = new ForumService(db);
        var thread = await service.CreateThreadAsync(accountA, new ForumThreadRequest
        {
            Title = "Satzung", Visibility = "Group", TargetGroupIds = [groupId]
        }, CancellationToken.None);
        Assert.True(thread.IsOwnThread);
        Assert.Empty(await service.GetThreadsAsync(accountB, CancellationToken.None));
        var post = await service.AddPostAsync(accountA, thread.ForumThreadId, new ForumPostRequest { Body = "Erster Beitrag" }, CancellationToken.None);
        Assert.Equal("Ada Lovelace", post.AuthorName);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.AddPostAsync(accountB, thread.ForumThreadId,
            new ForumPostRequest { Body = "Fremd" }, CancellationToken.None));
        var visible = Assert.Single(await service.GetThreadsAsync(accountA, CancellationToken.None));
        Assert.Single(visible.Posts);
        Assert.False(visible.Posts[0].IsOpeningPost);
        await service.UpdateStatusAsync(accountA, thread.ForumThreadId, new ForumThreadStatusRequest { Status = "Closed" }, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddPostAsync(accountA, thread.ForumThreadId,
            new ForumPostRequest { Body = "Gesperrt" }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateThreadAsync(accountB,
            new ForumThreadRequest { Title = "Ungültig", Visibility = "AllMembers", OpeningPost = " " }, CancellationToken.None));
        Assert.DoesNotContain(await service.GetThreadsAsync(accountB, CancellationToken.None), item => item.Title == "Ungültig");
        var publicThread = await service.CreateThreadAsync(accountB,
            new ForumThreadRequest { Title = "Offen", Visibility = "AllMembers", OpeningPost = "  Willkommen  " }, CancellationToken.None);
        var openingPost = Assert.Single(publicThread.Posts);
        Assert.Equal("Willkommen", openingPost.Body);
        Assert.True(openingPost.IsOpeningPost);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateStatusAsync(accountA, publicThread.ForumThreadId,
            new ForumThreadStatusRequest { Status = "Closed" }, CancellationToken.None));
    }

    /// <summary>Prüft die eigene Zahlungshistorie und die zeitliche Freigabe des Videomeeting-Links.</summary>
    [Fact]
    public async Task PaymentHistoryAndVideoMeetingLinkStayScopedToMemberAndMeetingWindow()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid(); var adminId = Guid.NewGuid();
        var memberA = Guid.NewGuid(); var accountA = Guid.NewGuid();
        var memberB = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        db.Users.Add(new Administrator { Id = adminId, OrganizationId = organizationId, UserName = "admin", Email = "admin@example.invalid", Status = "Active" });
        SeedMember(db, organizationId, memberA, "Ada", "Lovelace");
        SeedMember(db, organizationId, memberB, "Grace", "Hopper");
        db.MemberAccounts.Add(new MemberAccount { MemberAccountId = accountA, OrganizationId = organizationId, MemberId = memberA, Email = "a@x.invalid", NormalizedEmail = "A@X.INVALID", VerifiedAt = DateTimeOffset.UtcNow });
        var groupId = Guid.NewGuid();
        var contributionGroupId = Guid.NewGuid();
        db.Groups.Add(new Group { GroupId = groupId, OrganizationId = organizationId, Name = "Hauptverein", IsMainGroup = true });
        db.ContributionGroups.Add(new ContributionGroup { ContributionGroupId = contributionGroupId, OrganizationId = organizationId, Name = "Standard", AnnualAmount = 100m, Currency = "EUR", EntryRule = "Always", IsActive = true });
        var ownClaim = new ContributionClaim
        {
            ContributionClaimId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberA,
            ContributionGroupId = contributionGroupId, ContributionYear = 2026, Amount = 100m, Currency = "EUR",
            Status = "Paid", PaidAt = DateTimeOffset.UtcNow.AddDays(-2)
        };
        var otherClaim = new ContributionClaim
        {
            ContributionClaimId = Guid.NewGuid(), OrganizationId = organizationId, GroupId = groupId, MemberId = memberB,
            ContributionGroupId = contributionGroupId, ContributionYear = 2026, Amount = 100m, Currency = "EUR", Status = "Open"
        };
        db.ContributionClaims.AddRange(ownClaim, otherClaim);
        db.ContributionClaimEvents.Add(new ContributionClaimEvent
        {
            ContributionClaimEventId = Guid.NewGuid(), OrganizationId = organizationId,
            ContributionClaimId = ownClaim.ContributionClaimId, Kind = "Charge", Amount = 100m,
            Currency = "EUR", OccurredAt = DateTimeOffset.UtcNow.AddDays(-2)
        });
        var meetingService = new MeetingService(db);
        var now = DateTimeOffset.UtcNow;
        var created = await meetingService.CreateMeetingAsync(organizationId, adminId, new CreateMeetingRequest
        {
            Title = "Vorstandssitzung", StartsAt = now.AddMinutes(-5), EndsAt = now.AddHours(1), Visibility = "Internal"
        }, CancellationToken.None);
        var updated = await meetingService.UpdateMeetingAsync(organizationId, adminId, created.MeetingId, new UpdateMeetingRequest
        {
            Status = "Published", VideoMeetingUrl = "https://meet.example.invalid/raum"
        }, CancellationToken.None);
        Assert.Equal("https://meet.example.invalid/raum", updated!.VideoMeetingUrl);
        await Assert.ThrowsAsync<ArgumentException>(() => meetingService.UpdateMeetingAsync(organizationId, adminId, created.MeetingId,
            new UpdateMeetingRequest { VideoMeetingUrl = "http://example.invalid/raum" }, CancellationToken.None));
        await db.SaveChangesAsync();
        var memberMeeting = Assert.Single(await meetingService.GetPublishedMeetingsForMemberAsync(accountA, CancellationToken.None));
        Assert.Equal("https://meet.example.invalid/raum", memberMeeting.VideoMeetingUrl);
        var portalService = new MemberPortalService(db);
        var history = await portalService.GetPaymentHistoryAsync(accountA, CancellationToken.None);
        Assert.Equal(ownClaim.ContributionClaimId, Assert.Single(history.Claims).ContributionClaimId);
        Assert.Equal("Charge", Assert.Single(history.Payments).Kind);

        await meetingService.UpdateMeetingAsync(organizationId, adminId, created.MeetingId, new UpdateMeetingRequest
        {
            StartsAt = now.AddHours(-2), EndsAt = now.AddHours(-1)
        }, CancellationToken.None);
        var ended = Assert.Single(await meetingService.GetPublishedMeetingsForMemberAsync(accountA, CancellationToken.None));
        Assert.Null(ended.VideoMeetingUrl);
    }

    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId) =>
        db.Organizations.Add(new Organization { OrganizationId = organizationId, Name = "Testverein", TimeZone = "Europe/Berlin", CreatedAt = DateTimeOffset.UtcNow });

    private static void SeedMember(WeVereinDbContext db, Guid organizationId, Guid memberId, string firstName, string lastName) =>
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person",
            FirstName = firstName, LastName = lastName, PrimaryEmail = $"{firstName.ToLowerInvariant()}@example.invalid",
            Status = "Active", EntryDate = new DateOnly(2020, 1, 1)
        });
}
