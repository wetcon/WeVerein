using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Abstimmungen für Administrierende und die Stimmabgabe im Mitgliederbereich.</summary>
public interface IPollService
{
    Task<PollListResponse> GetPollsAsync(Guid organizationId, Guid actorId, CancellationToken cancellationToken);
    Task<PollResponse?> GetPollAsync(Guid organizationId, Guid actorId, Guid pollId, CancellationToken cancellationToken);
    Task<PollResponse> CreatePollAsync(Guid organizationId, Guid actorId, PollRequest request, CancellationToken cancellationToken);
    Task<PollResponse?> UpdatePollAsync(Guid organizationId, Guid actorId, Guid pollId, PollRequest request, CancellationToken cancellationToken);
    Task<bool> DeletePollAsync(Guid organizationId, Guid actorId, Guid pollId, bool confirmed, CancellationToken cancellationToken);
    Task<IReadOnlyList<MemberPollResponse>> GetMemberPollsAsync(Guid memberAccountId, CancellationToken cancellationToken);
    Task<MemberPollResponse> VoteAsync(Guid memberAccountId, Guid pollId, PollVoteRequest request, CancellationToken cancellationToken);
}

/// <summary>Implementiert Abstimmungen mit Zeitfenster, Sichtbarkeit, Anonymität und einmaliger Stimmabgabe.</summary>
public sealed class PollService(WeVereinDbContext db) : IPollService
{
    private const int MaximumOptions = 100;

    /// <summary>Liefert alle Abstimmungen der Organisation für die Verwaltung.</summary>
    public async Task<PollListResponse> GetPollsAsync(Guid organizationId, Guid actorId, CancellationToken cancellationToken)
    {
        var polls = await db.Polls.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.PollId).ToListAsync(cancellationToken);
        var pollIds = polls.Select(poll => poll.PollId).ToArray();
        var options = await db.PollOptions.AsNoTracking().Where(item => pollIds.Contains(item.PollId))
            .OrderBy(item => item.SortOrder).ThenBy(item => item.PollOptionId).ToListAsync(cancellationToken);
        var responses = new List<PollResponse>();
        foreach (var poll in polls)
            responses.Add(await BuildAdminResponseAsync(poll, options.Where(item => item.PollId == poll.PollId).ToArray(), cancellationToken));
        var timeZone = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleOrDefaultAsync(cancellationToken) ?? "UTC";
        return new PollListResponse(responses, timeZone);
    }

    /// <summary>Liefert eine einzelne Abstimmung mit Ergebnissen und optionalen Wählerangaben.</summary>
    public async Task<PollResponse?> GetPollAsync(Guid organizationId, Guid actorId, Guid pollId, CancellationToken cancellationToken)
    {
        var poll = await db.Polls.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.PollId == pollId, cancellationToken);
        if (poll is null) return null;
        var options = await db.PollOptions.AsNoTracking().Where(item => item.PollId == pollId)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.PollOptionId).ToListAsync(cancellationToken);
        return await BuildAdminResponseAsync(poll, options, cancellationToken);
    }

    /// <summary>Legt eine Abstimmung samt Optionen an und protokolliert die Erstellung.</summary>
    public async Task<PollResponse> CreatePollAsync(Guid organizationId, Guid actorId, PollRequest request, CancellationToken cancellationToken)
    {
        var validated = await ValidateRequestAsync(organizationId, request, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var poll = new Poll
        {
            PollId = Guid.NewGuid(), OrganizationId = organizationId, Title = validated.Title,
            Description = validated.Description, SelectionMode = validated.SelectionMode,
            Visibility = validated.Visibility, TargetGroupIds = JsonSerializer.Serialize(validated.TargetGroupIds),
            OpensAt = validated.OpensAt, ClosesAt = validated.ClosesAt, ResultVisibility = validated.ResultVisibility,
            IsAnonymous = validated.IsAnonymous, Status = StatusAt(validated.OpensAt, validated.ClosesAt, now),
            CreatedBy = actorId, CreatedAt = now, UpdatedAt = now
        };
        var options = validated.Options.Select((text, index) => new PollOption
        {
            PollOptionId = Guid.NewGuid(), PollId = poll.PollId, Text = text, SortOrder = index
        }).ToArray();
        db.Polls.Add(poll);
        db.PollOptions.AddRange(options);
        AddAudit(organizationId, actorId, poll.PollId, "PollCreated", "Abstimmung angelegt.");
        await db.SaveChangesAsync(cancellationToken);
        return await BuildAdminResponseAsync(poll, options, cancellationToken);
    }

    /// <summary>Ändert eine noch nicht geöffnete Abstimmung ohne Stimmen und protokolliert die Änderung.</summary>
    public async Task<PollResponse?> UpdatePollAsync(Guid organizationId, Guid actorId, Guid pollId, PollRequest request, CancellationToken cancellationToken)
    {
        var poll = await db.Polls.SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.PollId == pollId, cancellationToken);
        if (poll is null) return null;
        var currentStatus = StatusAt(poll.OpensAt, poll.ClosesAt, DateTimeOffset.UtcNow);
        if (currentStatus != "Scheduled" || await db.PollVotes.AnyAsync(item => item.PollId == pollId, cancellationToken))
            throw new InvalidOperationException("Die Abstimmung kann nicht mehr geändert werden.");
        var validated = await ValidateRequestAsync(organizationId, request, cancellationToken);
        poll.Title = validated.Title; poll.Description = validated.Description; poll.SelectionMode = validated.SelectionMode;
        poll.Visibility = validated.Visibility; poll.TargetGroupIds = JsonSerializer.Serialize(validated.TargetGroupIds);
        poll.OpensAt = validated.OpensAt; poll.ClosesAt = validated.ClosesAt; poll.ResultVisibility = validated.ResultVisibility;
        poll.IsAnonymous = validated.IsAnonymous; poll.Status = StatusAt(validated.OpensAt, validated.ClosesAt, DateTimeOffset.UtcNow);
        poll.UpdatedAt = DateTimeOffset.UtcNow;
        var existingOptions = await db.PollOptions.Where(item => item.PollId == pollId).ToListAsync(cancellationToken);
        db.PollOptions.RemoveRange(existingOptions);
        var options = validated.Options.Select((text, index) => new PollOption
        {
            PollOptionId = Guid.NewGuid(), PollId = pollId, Text = text, SortOrder = index
        }).ToArray();
        db.PollOptions.AddRange(options);
        AddAudit(organizationId, actorId, pollId, "PollUpdated", "Abstimmung geändert.");
        await db.SaveChangesAsync(cancellationToken);
        return await BuildAdminResponseAsync(poll, options, cancellationToken);
    }

    /// <summary>Löscht eine Abstimmung samt Optionen und Stimmen nach Bestätigung und protokolliert das Löschen.</summary>
    public async Task<bool> DeletePollAsync(Guid organizationId, Guid actorId, Guid pollId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Das Löschen der Abstimmung muss ausdrücklich bestätigt werden.");
        var poll = await db.Polls.SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.PollId == pollId, cancellationToken);
        if (poll is null) return false;
        var options = await db.PollOptions.Where(item => item.PollId == pollId).ToListAsync(cancellationToken);
        var votes = await db.PollVotes.Where(item => item.PollId == pollId).ToListAsync(cancellationToken);
        db.PollVotes.RemoveRange(votes);
        db.PollOptions.RemoveRange(options);
        db.Polls.Remove(poll);
        AddAudit(organizationId, actorId, pollId, "PollDeleted", "Abstimmung gelöscht.");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Liefert dem angemeldeten Mitglied alle offenen und abgeschlossenen Abstimmungen seines Teilnehmerkreises.</summary>
    public async Task<IReadOnlyList<MemberPollResponse>> GetMemberPollsAsync(Guid memberAccountId, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var polls = await db.Polls.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId)
            .OrderByDescending(item => item.OpensAt).ThenBy(item => item.PollId).ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var visiblePolls = polls.Where(poll => poll.OpensAt <= now && IsEligible(poll, ReadGroupIds(poll.TargetGroupIds), groupIds)).ToArray();
        if (visiblePolls.Length == 0) return [];
        var pollIds = visiblePolls.Select(poll => poll.PollId).ToArray();
        var options = await db.PollOptions.AsNoTracking().Where(item => pollIds.Contains(item.PollId))
            .OrderBy(item => item.SortOrder).ThenBy(item => item.PollOptionId).ToListAsync(cancellationToken);
        var votes = await db.PollVotes.AsNoTracking().Where(item => pollIds.Contains(item.PollId))
            .ToListAsync(cancellationToken);
        var optionsByPoll = options.ToLookup(item => item.PollId);
        var votesByPoll = votes.ToLookup(item => item.PollId);
        return visiblePolls.Select(poll => BuildMemberResponse(poll, StatusAt(poll.OpensAt, poll.ClosesAt, now),
            optionsByPoll[poll.PollId].ToArray(), votesByPoll[poll.PollId].ToArray(), member.MemberId)).ToArray();
    }

    /// <summary>Speichert eine vollständige, einmalige Stimmabgabe eines berechtigten Mitglieds.</summary>
    public async Task<MemberPollResponse> VoteAsync(Guid memberAccountId, Guid pollId, PollVoteRequest request, CancellationToken cancellationToken)
    {
        var (account, member, groupIds) = await LoadMemberContextAsync(memberAccountId, cancellationToken);
        var poll = await db.Polls.SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId && item.PollId == pollId, cancellationToken)
            ?? throw new KeyNotFoundException("Die Abstimmung wurde nicht gefunden.");
        var now = DateTimeOffset.UtcNow;
        var status = StatusAt(poll.OpensAt, poll.ClosesAt, now);
        if (!IsEligible(poll, ReadGroupIds(poll.TargetGroupIds), groupIds))
            throw new KeyNotFoundException("Die Abstimmung wurde nicht gefunden.");
        if (status != "Open") throw new InvalidOperationException("Die Abstimmung ist nicht geöffnet.");
        var options = await db.PollOptions.AsNoTracking().Where(item => item.PollId == pollId).ToListAsync(cancellationToken);
        var optionIds = (request.OptionIds ?? []).Distinct().ToArray();
        if (optionIds.Length == 0 || optionIds.Length != (request.OptionIds ?? []).Count ||
            optionIds.Any(id => options.All(option => option.PollOptionId != id)))
            throw new ArgumentException("Die Auswahl enthält ungültige oder doppelte Optionen.");
        if (poll.SelectionMode == "Single" && optionIds.Length != 1)
            throw new ArgumentException("Es darf genau eine Option gewählt werden.");
        if (await db.PollVotes.AnyAsync(item => item.PollId == pollId && item.VoterMemberId == member.MemberId, cancellationToken))
            throw new InvalidOperationException("Für diese Abstimmung wurde bereits abgestimmt.");
        foreach (var optionId in optionIds)
            db.PollVotes.Add(new PollVote
            {
                PollVoteId = Guid.NewGuid(), PollId = pollId, PollOptionId = optionId,
                VoterMemberId = member.MemberId, SubmittedAt = now
            });
        await db.SaveChangesAsync(cancellationToken);
        var votes = await db.PollVotes.AsNoTracking().Where(item => item.PollId == pollId).ToListAsync(cancellationToken);
        return BuildMemberResponse(poll, status, options.ToArray(), votes, member.MemberId);
    }

    /// <summary>Validiert alle Felder und Optionen einer Abstimmung.</summary>
    private async Task<ValidatedPoll> ValidateRequestAsync(Guid organizationId, PollRequest request, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim() ?? "";
        if (title.Length == 0 || title.Length > 200) throw new ArgumentException("Title is required and cannot exceed 200 characters.");
        var description = MemberPortalAccess.Normalize(request.Description);
        if (description?.Length > 2000) throw new ArgumentException("Description cannot exceed 2000 characters.");
        var selectionMode = request.SelectionMode?.Trim() ?? "";
        if (selectionMode is not ("Single" or "Multiple")) throw new ArgumentException("SelectionMode must be Single or Multiple.");
        var visibility = request.Visibility?.Trim() ?? "";
        if (visibility is not ("AllMembers" or "Group")) throw new ArgumentException("Visibility must be AllMembers or Group.");
        var targetGroupIds = visibility == "Group"
            ? (request.TargetGroupIds ?? []).Where(id => id != Guid.Empty).Distinct().ToArray() : [];
        if (visibility == "Group")
        {
            if (targetGroupIds.Length == 0) throw new ArgumentException("Group visibility requires at least one target group.");
            var valid = await db.Groups.CountAsync(group => group.OrganizationId == organizationId && !group.IsDeleted &&
                targetGroupIds.Contains(group.GroupId), cancellationToken);
            if (valid != targetGroupIds.Length) throw new ArgumentException("One or more target groups are not available in this organization.");
        }
        if (request.OpensAt is null || request.ClosesAt is null) throw new ArgumentException("OpensAt and ClosesAt are required.");
        var opensAt = request.OpensAt.Value.ToUniversalTime(); var closesAt = request.ClosesAt.Value.ToUniversalTime();
        if (opensAt >= closesAt) throw new ArgumentException("OpensAt must be before ClosesAt.");
        var resultVisibility = request.ResultVisibility?.Trim() ?? "";
        if (resultVisibility is not ("Always" or "AfterClose")) throw new ArgumentException("ResultVisibility must be Always or AfterClose.");
        var optionValues = request.Options?.ToArray() ?? [];
        if (optionValues.Length is < 2 or > MaximumOptions) throw new ArgumentException("Provide at least two and at most 100 options.");
        var options = optionValues.Select(value => value?.Trim() ?? "").ToArray();
        if (options.Any(value => value.Length == 0 || value.Length > 200))
            throw new ArgumentException("Each option requires nonempty text of at most 200 characters.");
        return new ValidatedPoll(title, description, selectionMode, visibility, targetGroupIds, opensAt, closesAt,
            resultVisibility, request.IsAnonymous ?? true, options);
    }

    /// <summary>Bildet die administrative Antwort mit Ergebnissen und optionalen Wählerangaben.</summary>
    private async Task<PollResponse> BuildAdminResponseAsync(Poll poll, IReadOnlyList<PollOption> options, CancellationToken cancellationToken)
    {
        var votes = await db.PollVotes.AsNoTracking().Where(item => item.PollId == poll.PollId).ToListAsync(cancellationToken);
        var totalVoters = votes.Select(item => item.VoterMemberId).Distinct().Count();
        var results = options.Select(option =>
        {
            var count = votes.Count(item => item.PollOptionId == option.PollOptionId);
            var percent = totalVoters == 0 ? 0m : Math.Round(count * 100m / totalVoters, 1);
            return new PollResultResponse(option.PollOptionId, option.Text, count, percent);
        }).ToArray();
        IReadOnlyList<PollVoterResponse> voters = [];
        if (!poll.IsAnonymous && votes.Count > 0)
        {
            var memberIds = votes.Select(item => item.VoterMemberId).Distinct().ToArray();
            var members = await db.Members.AsNoTracking().Where(item => item.OrganizationId == poll.OrganizationId &&
                memberIds.Contains(item.MemberId)).ToListAsync(cancellationToken);
            var names = members.ToDictionary(item => item.MemberId, MemberPortalAccess.DisplayName);
            voters = votes.GroupBy(item => item.VoterMemberId).Select(group => new PollVoterResponse(
                group.Key, names.GetValueOrDefault(group.Key, "Unbekanntes Mitglied"),
                group.Select(item => item.PollOptionId).ToArray())).ToArray();
        }
        return new PollResponse(poll.PollId, poll.Title, poll.Description, poll.SelectionMode, poll.Visibility,
            ReadGroupIds(poll.TargetGroupIds), poll.OpensAt, poll.ClosesAt, poll.ResultVisibility, poll.IsAnonymous,
            StatusAt(poll.OpensAt, poll.ClosesAt, DateTimeOffset.UtcNow),
            options.Select(item => new PollOptionResponse(item.PollOptionId, item.Text, item.SortOrder)).ToArray(),
            results, totalVoters, voters);
    }

    /// <summary>Bildet die Mitgliederantwort mit eigener Auswahl und sichtbaren Ergebnissen.</summary>
    private static MemberPollResponse BuildMemberResponse(
        Poll poll, string status, IReadOnlyList<PollOption> options, IReadOnlyList<PollVote> votes, Guid memberId)
    {
        var own = votes.Where(item => item.VoterMemberId == memberId).Select(item => item.PollOptionId).Distinct().ToArray();
        var totalVoters = votes.Select(item => item.VoterMemberId).Distinct().Count();
        var resultsVisible = poll.ResultVisibility == "Always" || status == "Closed";
        IReadOnlyList<PollResultResponse>? results = null;
        if (resultsVisible)
            results = options.Select(option =>
            {
                var count = votes.Count(item => item.PollOptionId == option.PollOptionId);
                var percent = totalVoters == 0 ? 0m : Math.Round(count * 100m / totalVoters, 1);
                return new PollResultResponse(option.PollOptionId, option.Text, count, percent);
            }).ToArray();
        return new MemberPollResponse(poll.PollId, poll.Title, poll.Description, poll.SelectionMode, status,
            poll.OpensAt, poll.ClosesAt, poll.IsAnonymous,
            options.Select(item => new PollOptionResponse(item.PollOptionId, item.Text, item.SortOrder)).ToArray(),
            own, own.Length > 0, results, totalVoters);
    }

    /// <summary>Lädt Mitglied und Konto für Mitgliederfunktionen.</summary>
    private async Task<(MemberAccount Account, Member Member, HashSet<Guid> GroupIds)> LoadMemberContextAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await MemberPortalAccess.LoadAccountAsync(db, memberAccountId, cancellationToken);
        var member = await MemberPortalAccess.LoadActiveMemberAsync(db, account, cancellationToken);
        var groups = await MemberPortalAccess.ActiveGroupIdsAsync(db, account.OrganizationId, account.MemberId, cancellationToken);
        return (account, member, groups);
    }

    /// <summary>Prüft die Teilnahmeberechtigung anhand der Sichtbarkeit und aktueller Gruppen.</summary>
    private static bool IsEligible(Poll poll, IReadOnlyCollection<Guid> targetGroupIds, HashSet<Guid> groupIds) =>
        MemberPortalAccess.IsVisible(poll.Visibility, targetGroupIds, groupIds);

    /// <summary>Leitet den Status aus dem Zeitfenster ab.</summary>
    public static string StatusAt(DateTimeOffset opensAt, DateTimeOffset closesAt, DateTimeOffset now) =>
        now < opensAt ? "Scheduled" : now >= closesAt ? "Closed" : "Open";

    /// <summary>Liest gespeicherte Gruppenkennungen defensiv.</summary>
    private static IReadOnlyList<Guid> ReadGroupIds(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try { return JsonSerializer.Deserialize<Guid[]>(value) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Protokolliert eine Administrationsaktion zur Abstimmung.</summary>
    private void AddAudit(Guid organizationId, Guid actorId, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = "Poll", EntityId = entityId, Action = action, OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = summary
        });

    /// <summary>Enthält validierte Eingabewerte einer Abstimmung.</summary>
    private sealed record ValidatedPoll(string Title, string? Description, string SelectionMode, string Visibility,
        IReadOnlyList<Guid> TargetGroupIds, DateTimeOffset OpensAt, DateTimeOffset ClosesAt, string ResultVisibility,
        bool IsAnonymous, IReadOnlyList<string> Options);
}
