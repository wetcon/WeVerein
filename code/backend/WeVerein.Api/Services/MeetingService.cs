using System.Text;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Sitzungen mit Tagesordnung, Protokoll, Beschlüssen und Anlagen.</summary>
public sealed class MeetingService(WeVereinDbContext dbContext) : IMeetingService
{
    /// <summary>Liefert eine Seite der Sitzungen mit ihren Unterlagen.</summary>
    public async Task<MeetingListResponse> GetMeetingsAsync(
        Guid organizationId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var meetings = dbContext.Meetings.AsNoTracking()
            .Include(meeting => meeting.Event).ThenInclude(item => item.Location)
            .Where(meeting => meeting.OrganizationId == organizationId);
        var count = await meetings.CountAsync(cancellationToken);
        var items = await meetings.OrderBy(meeting => meeting.Event.StartsAt)
            .ThenBy(meeting => meeting.MeetingId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var responses = await BuildResponsesAsync(organizationId, items, cancellationToken);
        var timeZone = await dbContext.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleOrDefaultAsync(cancellationToken) ?? "UTC";
        return new MeetingListResponse(responses, count, page, pageSize, timeZone);
    }

    /// <summary>Liefert eine einzelne Sitzung mit allen Unterlagen.</summary>
    public async Task<MeetingResponse?> GetMeetingAsync(
        Guid organizationId, Guid meetingId, CancellationToken cancellationToken)
    {
        var meeting = await dbContext.Meetings.AsNoTracking()
            .Include(item => item.Event).ThenInclude(item => item.Location)
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken);
        if (meeting is null) return null;
        return (await BuildResponsesAsync(organizationId, [meeting], cancellationToken))[0];
    }

    /// <summary>Legt eine Sitzung samt zugrunde liegendem Termin an.</summary>
    public async Task<MeetingResponse> CreateMeetingAsync(
        Guid organizationId, Guid actorId, CreateMeetingRequest request, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim() ?? "";
        if (title.Length == 0 || title.Length > 200) throw new ArgumentException("Title is required and cannot exceed 200 characters.");
        if (request.StartsAt is null || request.EndsAt is null) throw new ArgumentException("StartsAt and EndsAt are required.");
        var startsAt = request.StartsAt.Value.ToUniversalTime();
        var endsAt = request.EndsAt.Value.ToUniversalTime();
        if (endsAt < startsAt) throw new ArgumentException("EndsAt cannot be earlier than StartsAt.");
        var description = Normalize(request.Description);
        if (description?.Length > 5000) throw new ArgumentException("Description cannot exceed 5000 characters.");
        var visibility = string.IsNullOrWhiteSpace(request.Visibility) ? "Internal" : request.Visibility.Trim();
        if (visibility is not ("Public" or "Internal" or "Group"))
            throw new ArgumentException("Visibility must be Public, Internal or Group.");
        if (request.Capacity is <= 0) throw new ArgumentException("Capacity must be positive.");
        var (locationId, locationText) = request.LocationName is not null
            ? await ResolveLocationAsync(organizationId, request.LocationName, cancellationToken)
            : await ResolveLocationByIdAsync(organizationId, request.LocationId, cancellationToken);
        var targetGroupIds = visibility == "Group"
            ? (request.TargetGroupIds ?? []).Where(id => id != Guid.Empty).Distinct().ToArray()
            : [];
        if (visibility == "Group")
        {
            if (targetGroupIds.Length == 0) throw new ArgumentException("Group visibility requires at least one target group.");
            var validCount = await dbContext.Groups.CountAsync(group => group.OrganizationId == organizationId &&
                !group.IsDeleted && targetGroupIds.Contains(group.GroupId), cancellationToken);
            if (validCount != targetGroupIds.Length) throw new ArgumentException("One or more target groups are not available in this organization.");
        }
        var meetingEvent = new Event
        {
            EventId = Guid.NewGuid(), OrganizationId = organizationId, Title = title, Description = description,
            StartsAt = startsAt, EndsAt = endsAt, LocationId = locationId, LocationText = locationText, Visibility = visibility,
            TargetGroupIds = JsonSerializer.Serialize(targetGroupIds), Capacity = request.Capacity, OrganizerId = actorId
        };
        var meeting = new Meeting
        {
            MeetingId = Guid.NewGuid(), OrganizationId = organizationId, EventId = meetingEvent.EventId,
            Event = meetingEvent, Agenda = "[]", Status = "Draft"
        };
        dbContext.Meetings.Add(meeting);
        AddAudit(organizationId, actorId, meeting.MeetingId, "MeetingCreated", "Sitzung angelegt.");
        await dbContext.SaveChangesAsync(cancellationToken);
        await dbContext.Entry(meetingEvent).Reference(item => item.Location).LoadAsync(cancellationToken);
        return (await BuildResponsesAsync(organizationId, [meeting], cancellationToken))[0];
    }

    /// <summary>Löscht eine noch nicht veröffentlichte Sitzung samt Unterlagen und verknüpftem Termin nach Bestätigung.</summary>
    public async Task<bool> DeleteMeetingAsync(
        Guid organizationId, Guid actorId, Guid meetingId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Das Löschen der Sitzung muss ausdrücklich bestätigt werden.");
        var meeting = await dbContext.Meetings.Include(item => item.Event)
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken);
        if (meeting is null) return false;
        if (meeting.Status != "Draft")
            throw new InvalidOperationException("Nur noch nicht veröffentlichte Sitzungen können gelöscht werden.");
        var resolutions = await dbContext.Resolutions
            .Where(item => item.OrganizationId == organizationId && item.MeetingId == meetingId)
            .ToListAsync(cancellationToken);
        dbContext.Resolutions.RemoveRange(resolutions);
        var attachments = await dbContext.MeetingAttachments
            .Where(item => item.OrganizationId == organizationId && item.MeetingId == meetingId)
            .ToListAsync(cancellationToken);
        dbContext.MeetingAttachments.RemoveRange(attachments);
        var agendaItems = await dbContext.MeetingAgendaItems
            .Where(item => item.OrganizationId == organizationId && item.MeetingId == meetingId)
            .ToListAsync(cancellationToken);
        dbContext.MeetingAgendaItems.RemoveRange(agendaItems);
        var eventId = meeting.EventId;
        var notices = await dbContext.EventNotices
            .Where(item => item.OrganizationId == organizationId && item.EventId == eventId)
            .ToListAsync(cancellationToken);
        var noticeIds = notices.Select(item => item.EventNoticeId).ToArray();
        var deliveries = await dbContext.PushDeliveries
            .Where(item => noticeIds.Contains(item.EventNoticeId))
            .ToListAsync(cancellationToken);
        dbContext.PushDeliveries.RemoveRange(deliveries);
        dbContext.EventNotices.RemoveRange(notices);
        var invitations = await dbContext.EventInvitations
            .Where(item => item.OrganizationId == organizationId && item.EventId == eventId)
            .ToListAsync(cancellationToken);
        var invitationIds = invitations.Select(item => item.EventInvitationId).ToArray();
        var recipients = await dbContext.EventInvitationRecipients
            .Where(item => invitationIds.Contains(item.EventInvitationId))
            .ToListAsync(cancellationToken);
        dbContext.EventInvitationRecipients.RemoveRange(recipients);
        dbContext.EventInvitations.RemoveRange(invitations);
        var participations = await dbContext.EventParticipations
            .Where(item => item.OrganizationId == organizationId && item.EventId == eventId)
            .ToListAsync(cancellationToken);
        dbContext.EventParticipations.RemoveRange(participations);
        dbContext.Meetings.Remove(meeting);
        dbContext.Events.Remove(meeting.Event);
        AddAudit(organizationId, actorId, meetingId, "MeetingDeleted", "Sitzung und verknüpfter Termin gelöscht.");
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Ersetzt die geordnete Tagesordnung unter Erhalt der Kennungen und dokumentierter Punkte.</summary>
    public async Task<MeetingResponse?> UpdateAgendaAsync(
        Guid organizationId, Guid actorId, Guid meetingId, IReadOnlyList<MeetingAgendaEntryRequest> entries, CancellationToken cancellationToken)
    {
        if (entries.Count > 100) throw new ArgumentException("Provide up to 100 nonempty agenda items of at most 500 characters.");
        var meeting = await dbContext.Meetings.Include(item => item.Event).ThenInclude(item => item.Location)
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken);
        if (meeting is null) return null;
        var existing = await dbContext.MeetingAgendaItems
            .Where(item => item.OrganizationId == organizationId && item.MeetingId == meetingId)
            .OrderBy(item => item.SortOrder).ToListAsync(cancellationToken);
        var byId = existing.ToDictionary(item => item.AgendaItemId);
        var requestedIds = new HashSet<Guid>();
        var titles = new List<string>();
        var planned = new List<(MeetingAgendaItem Item, string Title)>();
        foreach (var entry in entries)
        {
            if (entry is null) throw new ArgumentException("Agenda entries cannot be empty.");
            var title = entry.Title?.Trim() ?? "";
            if (title.Length == 0 || title.Length > 500)
                throw new ArgumentException("Provide up to 100 nonempty agenda items of at most 500 characters.");
            titles.Add(title);
            if (entry.AgendaItemId is { } id)
            {
                if (!byId.TryGetValue(id, out var item) || !requestedIds.Add(id))
                    throw new ArgumentException("Ein Tagesordnungspunkt gehört nicht zu dieser Sitzung oder wurde mehrfach angegeben.");
                planned.Add((item, title));
            }
            else
            {
                planned.Add((new MeetingAgendaItem
                {
                    AgendaItemId = Guid.NewGuid(), OrganizationId = organizationId, MeetingId = meetingId, Title = title
                }, title));
            }
        }
        var removed = existing.Where(item => !requestedIds.Contains(item.AgendaItemId)).ToArray();
        foreach (var item in removed)
        {
            var documented = !string.IsNullOrWhiteSpace(item.Minutes) ||
                await dbContext.Resolutions.AnyAsync(resolution => resolution.OrganizationId == organizationId &&
                    resolution.MeetingId == meetingId && resolution.AgendaItemId == item.AgendaItemId, cancellationToken);
            if (documented)
                throw new ArgumentException($"Der Tagesordnungspunkt „{item.Title}“ ist bereits dokumentiert und kann nicht entfernt werden.");
        }
        dbContext.MeetingAgendaItems.RemoveRange(removed);
        for (var index = 0; index < planned.Count; index++)
        {
            var (item, title) = planned[index];
            item.Title = title;
            item.SortOrder = index;
            if (dbContext.Entry(item).State == EntityState.Detached) dbContext.MeetingAgendaItems.Add(item);
        }
        meeting.Agenda = JsonSerializer.Serialize(titles);
        AddAudit(organizationId, actorId, meetingId, "MeetingAgendaUpdated", "Tagesordnung geändert.");
        await dbContext.SaveChangesAsync(cancellationToken);
        return (await BuildResponsesAsync(organizationId, [meeting], cancellationToken))[0];
    }

    /// <summary>Speichert allgemeines Protokoll, TOP-Texte und Beschlussänderungen gemeinsam und prüft alle Bezüge vorab.</summary>
    public async Task<MeetingResponse?> UpdateMinutesAsync(
        Guid organizationId, Guid actorId, Guid meetingId, UpdateMeetingMinutesRequest request, CancellationToken cancellationToken)
    {
        var meeting = await dbContext.Meetings.Include(item => item.Event).ThenInclude(item => item.Location)
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken);
        if (meeting is null) return null;
        if (request.Items is null || request.Resolutions is null)
            throw new ArgumentException("Items und Resolutions müssen vollständig übergeben werden.");
        if (request.Minutes is { Length: > 20000 })
            throw new ArgumentException("Minutes cannot exceed 20000 characters.");
        var items = await dbContext.MeetingAgendaItems
            .Where(item => item.OrganizationId == organizationId && item.MeetingId == meetingId).ToListAsync(cancellationToken);
        var itemIds = items.Select(item => item.AgendaItemId).ToHashSet();
        var itemMinutes = new Dictionary<Guid, string?>();
        foreach (var entry in request.Items)
        {
            if (entry is null || !itemIds.Contains(entry.AgendaItemId) || itemMinutes.ContainsKey(entry.AgendaItemId))
                throw new ArgumentException("Ein Tagesordnungspunkt gehört nicht zu dieser Sitzung oder wurde mehrfach angegeben.");
            if (entry.Minutes is { Length: > 20000 })
                throw new ArgumentException("Der Protokolltext eines Tagesordnungspunkts darf höchstens 20000 Zeichen lang sein.");
            itemMinutes[entry.AgendaItemId] = Normalize(entry.Minutes);
        }
        var existingResolutions = await dbContext.Resolutions
            .Where(item => item.OrganizationId == organizationId && item.MeetingId == meetingId).ToListAsync(cancellationToken);
        var resolutionById = existingResolutions.ToDictionary(item => item.ResolutionId);
        var seenResolutions = new HashSet<Guid>();
        var removals = new List<Resolution>();
        var updates = new List<(Resolution Resolution, string Text, string Result, Guid? AgendaItemId)>();
        var additions = new List<(Resolution Resolution, string Text, string Result)>();
        foreach (var entry in request.Resolutions)
        {
            if (entry is null) throw new ArgumentException("Beschlüsse dürfen nicht leer sein.");
            if (entry.AgendaItemId is { } agendaItemId && !itemIds.Contains(agendaItemId))
                throw new ArgumentException("Der angegebene Tagesordnungspunkt gehört nicht zu dieser Sitzung.");
            if (entry.ResolutionId is { } resolutionId)
            {
                if (!resolutionById.TryGetValue(resolutionId, out var resolution) || !seenResolutions.Add(resolutionId))
                    throw new ArgumentException("Ein Beschluss gehört nicht zu dieser Sitzung oder wurde mehrfach angegeben.");
                if (entry.Remove)
                {
                    removals.Add(resolution);
                    continue;
                }
                var (text, result) = ValidateResolution(new ResolutionRequest { Text = entry.Text, Result = entry.Result });
                updates.Add((resolution, text, result, entry.AgendaItemId));
            }
            else
            {
                if (entry.Remove) throw new ArgumentException("Ein neuer Beschluss kann nicht entfernt werden.");
                var (text, result) = ValidateResolution(new ResolutionRequest { Text = entry.Text, Result = entry.Result });
                additions.Add((new Resolution
                {
                    ResolutionId = Guid.NewGuid(), OrganizationId = organizationId, MeetingId = meetingId,
                    AgendaItemId = entry.AgendaItemId, Text = text, Result = result, DecidedAt = DateTimeOffset.UtcNow
                }, text, result));
            }
        }
        var itemMinutesChanged = false;
        foreach (var item in items)
        {
            if (!itemMinutes.TryGetValue(item.AgendaItemId, out var minutes)) continue;
            if (string.Equals(item.Minutes, minutes, StringComparison.Ordinal)) continue;
            item.Minutes = minutes;
            itemMinutesChanged = true;
        }
        if (request.Minutes is not null)
        {
            var minutes = Normalize(request.Minutes);
            if (!string.Equals(meeting.Minutes, minutes, StringComparison.Ordinal))
            {
                meeting.Minutes = minutes;
                AddAudit(organizationId, actorId, meetingId, "MeetingMinutesUpdated", "Protokoll geändert.");
            }
        }
        if (itemMinutesChanged)
            AddAudit(organizationId, actorId, meetingId, "MeetingMinutesUpdated", "Protokoll der Tagesordnungspunkte geändert.");
        foreach (var resolution in removals)
        {
            dbContext.Resolutions.Remove(resolution);
            AddAudit(organizationId, actorId, resolution.ResolutionId, "ResolutionDeleted", "Beschluss entfernt.", "Resolution");
        }
        foreach (var (resolution, text, result, agendaItemId) in updates)
        {
            resolution.Text = text;
            resolution.Result = result;
            if (agendaItemId is not null) resolution.AgendaItemId = agendaItemId;
            AddAudit(organizationId, actorId, resolution.ResolutionId, "ResolutionUpdated", "Beschluss geändert.", "Resolution");
        }
        foreach (var (resolution, _, _) in additions)
        {
            dbContext.Resolutions.Add(resolution);
            AddAudit(organizationId, actorId, resolution.ResolutionId, "ResolutionRecorded", "Beschluss dokumentiert.", "Resolution");
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        return (await BuildResponsesAsync(organizationId, [meeting], cancellationToken))[0];
    }

    /// <summary>Aktualisiert Status, Protokoll und Sitzungsdaten und protokolliert Veröffentlichungen.</summary>
    public async Task<MeetingResponse?> UpdateMeetingAsync(
        Guid organizationId, Guid actorId, Guid meetingId, UpdateMeetingRequest request, CancellationToken cancellationToken)
    {
        var meeting = await dbContext.Meetings.Include(item => item.Event).ThenInclude(item => item.Location)
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken);
        if (meeting is null) return null;

        if (request.Title is not null)
        {
            var title = request.Title.Trim();
            if (title.Length == 0 || title.Length > 200) throw new ArgumentException("Title is required and cannot exceed 200 characters.");
            meeting.Event.Title = title;
        }
        if (request.Description is not null)
        {
            var description = Normalize(request.Description);
            if (description?.Length > 5000) throw new ArgumentException("Description cannot exceed 5000 characters.");
            meeting.Event.Description = description;
        }
        if (request.StartsAt is { } startsAt) meeting.Event.StartsAt = startsAt.ToUniversalTime();
        if (request.EndsAt is { } endsAt) meeting.Event.EndsAt = endsAt.ToUniversalTime();
        if (meeting.Event.EndsAt < meeting.Event.StartsAt)
            throw new ArgumentException("EndsAt cannot be earlier than StartsAt.");
        if (request.Visibility is not null)
        {
            var visibility = request.Visibility.Trim();
            if (visibility is not ("Public" or "Internal" or "Group"))
                throw new ArgumentException("Visibility must be Public, Internal or Group.");
            meeting.Event.Visibility = visibility;
        }
        if (request.Visibility is not null || request.TargetGroupIds is not null)
        {
            var targetGroupIds = meeting.Event.Visibility == "Group"
                ? (request.TargetGroupIds ?? ReadGroupIds(meeting.Event.TargetGroupIds)).Where(id => id != Guid.Empty).Distinct().ToArray()
                : [];
            if (meeting.Event.Visibility == "Group")
            {
                if (targetGroupIds.Length == 0) throw new ArgumentException("Group visibility requires at least one target group.");
                var validCount = await dbContext.Groups.CountAsync(group => group.OrganizationId == organizationId &&
                    !group.IsDeleted && targetGroupIds.Contains(group.GroupId), cancellationToken);
                if (validCount != targetGroupIds.Length) throw new ArgumentException("One or more target groups are not available in this organization.");
            }
            meeting.Event.TargetGroupIds = JsonSerializer.Serialize(targetGroupIds);
        }
        if (request.ClearLocation)
        {
            meeting.Event.LocationId = null;
            meeting.Event.LocationText = null;
        }
        else if (request.LocationName is not null)
        {
            var (locationId, locationText) = await ResolveLocationAsync(organizationId, request.LocationName, cancellationToken);
            meeting.Event.LocationId = locationId;
            meeting.Event.LocationText = locationText;
        }
        else if (request.LocationId is { } locationId)
        {
            if (!await dbContext.Locations.AnyAsync(item => item.OrganizationId == organizationId && item.LocationId == locationId, cancellationToken))
                throw new ArgumentException("The selected location is not available in this organization.");
            meeting.Event.LocationId = locationId;
            meeting.Event.LocationText = null;
        }
        if (request.ClearCapacity) meeting.Event.Capacity = null;
        else if (request.Capacity is { } capacity)
        {
            if (capacity <= 0) throw new ArgumentException("Capacity must be positive.");
            meeting.Event.Capacity = capacity;
        }
        if (request.ClearVideoMeetingUrl)
        {
            if (meeting.VideoMeetingUrl is not null)
            {
                meeting.VideoMeetingUrl = null;
                AddAudit(organizationId, actorId, meetingId, "MeetingVideoLinkUpdated", "Videomeeting-Verweis entfernt.");
            }
        }
        else if (request.VideoMeetingUrl is not null)
        {
            var videoUrl = ValidateVideoMeetingUrl(request.VideoMeetingUrl);
            if (!string.Equals(meeting.VideoMeetingUrl, videoUrl, StringComparison.Ordinal))
            {
                meeting.VideoMeetingUrl = videoUrl;
                AddAudit(organizationId, actorId, meetingId, "MeetingVideoLinkUpdated", "Videomeeting-Verweis geändert.");
            }
        }

        if (request.Status is not null)
        {
            if (request.Status is not ("Draft" or "Published" or "Archived"))
                throw new ArgumentException("Status must be Draft, Published, or Archived.");
            var previousStatus = meeting.Status;
            meeting.Status = request.Status;
            if (request.Status == "Published" && previousStatus != "Published")
            {
                meeting.PublishedAt = DateTimeOffset.UtcNow;
                AddAudit(organizationId, actorId, meetingId, "MeetingPublished", "Sitzungsprotokoll veröffentlicht.");
            }
            else if (previousStatus != request.Status)
            {
                AddAudit(organizationId, actorId, meetingId, "MeetingUpdated", $"Sitzungsstatus geändert: {previousStatus} → {request.Status}");
            }
        }
        if (request.Minutes is not null)
        {
            if (request.Minutes.Length > 20000) throw new ArgumentException("Minutes cannot exceed 20000 characters.");
            var minutes = string.IsNullOrWhiteSpace(request.Minutes) ? null : request.Minutes.Trim();
            if (!string.Equals(meeting.Minutes, minutes, StringComparison.Ordinal))
            {
                meeting.Minutes = minutes;
                AddAudit(organizationId, actorId, meetingId, "MeetingMinutesUpdated", "Protokoll geändert.");
            }
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        return (await BuildResponsesAsync(organizationId, [meeting], cancellationToken))[0];
    }

    /// <summary>Liefert die Beschlüsse einer Sitzung.</summary>
    public async Task<IReadOnlyList<ResolutionResponse>?> GetResolutionsAsync(
        Guid organizationId, Guid meetingId, CancellationToken cancellationToken)
    {
        if (!await dbContext.Meetings.AnyAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken))
            return null;
        return await dbContext.Resolutions.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.MeetingId == meetingId)
            .OrderBy(item => item.DecidedAt).ThenBy(item => item.ResolutionId)
            .Select(item => new ResolutionResponse(item.ResolutionId, item.MeetingId, item.Text, item.Result, item.DecidedAt, item.AgendaItemId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Erfasst einen Beschluss einer Sitzung.</summary>
    public async Task<ResolutionResponse?> CreateResolutionAsync(
        Guid organizationId, Guid actorId, Guid meetingId, ResolutionRequest request, CancellationToken cancellationToken)
    {
        if (!await dbContext.Meetings.AnyAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken))
            return null;
        if (request.AgendaItemId is { } agendaItemId && !await dbContext.MeetingAgendaItems.AnyAsync(item =>
                item.OrganizationId == organizationId && item.MeetingId == meetingId && item.AgendaItemId == agendaItemId, cancellationToken))
            throw new ArgumentException("Der angegebene Tagesordnungspunkt gehört nicht zu dieser Sitzung.");
        var (text, result) = ValidateResolution(request);
        var resolution = new Resolution
        {
            ResolutionId = Guid.NewGuid(), OrganizationId = organizationId, MeetingId = meetingId,
            AgendaItemId = request.AgendaItemId,
            Text = text, Result = result, DecidedAt = request.DecidedAt?.ToUniversalTime() ?? DateTimeOffset.UtcNow
        };
        dbContext.Resolutions.Add(resolution);
        AddAudit(organizationId, actorId, resolution.ResolutionId, "ResolutionRecorded", "Beschluss dokumentiert.", "Resolution");
        await dbContext.SaveChangesAsync(cancellationToken);
        return new ResolutionResponse(resolution.ResolutionId, meetingId, resolution.Text, resolution.Result, resolution.DecidedAt, resolution.AgendaItemId);
    }

    /// <summary>Ändert einen Beschluss einer Sitzung.</summary>
    public async Task<ResolutionResponse?> UpdateResolutionAsync(
        Guid organizationId, Guid actorId, Guid meetingId, Guid resolutionId, ResolutionRequest request, CancellationToken cancellationToken)
    {
        var resolution = await dbContext.Resolutions.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MeetingId == meetingId && item.ResolutionId == resolutionId, cancellationToken);
        if (resolution is null) return null;
        if (request.Text is not null || request.Result is not null)
        {
            var (text, result) = ValidateResolution(new ResolutionRequest
            {
                Text = request.Text ?? resolution.Text, Result = request.Result ?? resolution.Result
            });
            resolution.Text = text;
            resolution.Result = result;
        }
        if (request.DecidedAt is { } decidedAt) resolution.DecidedAt = decidedAt.ToUniversalTime();
        if (request.AgendaItemId is { } agendaItemId)
        {
            if (!await dbContext.MeetingAgendaItems.AnyAsync(item => item.OrganizationId == organizationId &&
                    item.MeetingId == meetingId && item.AgendaItemId == agendaItemId, cancellationToken))
                throw new ArgumentException("Der angegebene Tagesordnungspunkt gehört nicht zu dieser Sitzung.");
            resolution.AgendaItemId = agendaItemId;
        }
        AddAudit(organizationId, actorId, resolutionId, "ResolutionUpdated", "Beschluss geändert.", "Resolution");
        await dbContext.SaveChangesAsync(cancellationToken);
        return new ResolutionResponse(resolution.ResolutionId, meetingId, resolution.Text, resolution.Result, resolution.DecidedAt, resolution.AgendaItemId);
    }

    /// <summary>Entfernt einen Beschluss einer Sitzung.</summary>
    public async Task<bool> DeleteResolutionAsync(
        Guid organizationId, Guid actorId, Guid meetingId, Guid resolutionId, CancellationToken cancellationToken)
    {
        var resolution = await dbContext.Resolutions.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MeetingId == meetingId && item.ResolutionId == resolutionId, cancellationToken);
        if (resolution is null) return false;
        dbContext.Resolutions.Remove(resolution);
        AddAudit(organizationId, actorId, resolutionId, "ResolutionDeleted", "Beschluss entfernt.", "Resolution");
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Speichert eine Sitzungsanlage und protokolliert den Upload.</summary>
    public async Task<MeetingAttachmentResponse?> AddAttachmentAsync(
        Guid organizationId, Guid actorId, Guid meetingId, string fileName, string contentType, byte[] data, CancellationToken cancellationToken)
    {
        if (!await dbContext.Meetings.AnyAsync(item => item.OrganizationId == organizationId && item.MeetingId == meetingId, cancellationToken))
            return null;
        var attachment = new MeetingAttachment
        {
            MeetingAttachmentId = Guid.NewGuid(), OrganizationId = organizationId, MeetingId = meetingId,
            FileName = fileName, ContentType = contentType, FileData = data,
            UploadedAt = DateTimeOffset.UtcNow, UploadedBy = actorId
        };
        dbContext.MeetingAttachments.Add(attachment);
        AddAudit(organizationId, actorId, meetingId, "MeetingAttachmentUploaded", "Sitzungsanlage hinzugefügt.");
        await dbContext.SaveChangesAsync(cancellationToken);
        return new MeetingAttachmentResponse(attachment.MeetingAttachmentId, meetingId, attachment.FileName,
            attachment.ContentType, attachment.FileData.Length, attachment.UploadedAt);
    }

    /// <summary>Liefert eine Sitzungsanlage für berechtigte Administrierende.</summary>
    public async Task<MeetingAttachmentContent?> GetAttachmentAsync(
        Guid organizationId, Guid meetingId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var attachment = await dbContext.MeetingAttachments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MeetingId == meetingId && item.MeetingAttachmentId == attachmentId, cancellationToken);
        return attachment is null ? null : ToContent(attachment);
    }

    /// <summary>Erzeugt das gespeicherte Sitzungsprotokoll als PDF-Download für berechtigte Konten.</summary>
    public async Task<MeetingPdfContent?> GetMeetingPdfAsync(
        Guid organizationId, Guid meetingId, CancellationToken cancellationToken)
    {
        var meeting = await GetMeetingAsync(organizationId, meetingId, cancellationToken);
        if (meeting is null) return null;
        var organization = await dbContext.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => new { item.Name, item.TimeZone }).SingleOrDefaultAsync(cancellationToken);
        var data = MeetingPdfRenderer.Render(meeting, organization?.Name ?? "", organization?.TimeZone ?? "UTC");
        return new MeetingPdfContent(BuildPdfFileName(meeting.Title), data);
    }

    /// <summary>Erstellt aus dem Sitzungstitel einen lesbaren, sicheren PDF-Dateinamen.</summary>
    private static string BuildPdfFileName(string title)
    {
        var builder = new StringBuilder();
        var pendingSeparator = false;
        foreach (var character in title.Trim())
        {
            var replacement = character switch
            {
                'Ä' or 'ä' => "ae", 'Ö' or 'ö' => "oe", 'Ü' or 'ü' => "ue", 'ß' => "ss",
                _ => character is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9')
                    ? character.ToString().ToLowerInvariant() : ""
            };
            if (replacement.Length == 0)
            {
                pendingSeparator = builder.Length > 0;
                continue;
            }
            if (pendingSeparator && builder.Length < 80)
            {
                builder.Append('-');
                pendingSeparator = false;
            }
            if (builder.Length + replacement.Length > 80) break;
            builder.Append(replacement);
        }
        var slug = builder.ToString().Trim('-');
        return $"protokoll-{(slug.Length == 0 ? "sitzung" : slug)}.pdf";
    }

    /// <summary>Entfernt eine Sitzungsanlage.</summary>
    public async Task<bool> DeleteAttachmentAsync(
        Guid organizationId, Guid actorId, Guid meetingId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var attachment = await dbContext.MeetingAttachments.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MeetingId == meetingId && item.MeetingAttachmentId == attachmentId, cancellationToken);
        if (attachment is null) return false;
        dbContext.MeetingAttachments.Remove(attachment);
        AddAudit(organizationId, actorId, meetingId, "MeetingAttachmentDeleted", "Sitzungsanlage entfernt.");
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Liefert einem Mitglied ausschließlich veröffentlichte Sitzungen seiner Zielgruppe.</summary>
    public async Task<IReadOnlyList<MeetingResponse>> GetPublishedMeetingsForMemberAsync(
        Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await dbContext.MemberAccounts.AsNoTracking().SingleAsync(item => item.MemberAccountId == memberAccountId, cancellationToken);
        var meetings = await dbContext.Meetings.AsNoTracking()
            .Include(item => item.Event).ThenInclude(item => item.Location)
            .Where(item => item.OrganizationId == account.OrganizationId && item.Status == "Published")
            .OrderByDescending(item => item.Event.StartsAt).ThenBy(item => item.MeetingId).ToListAsync(cancellationToken);
        var groupIds = await ActiveGroupIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        var visible = meetings.Where(item => IsVisible(item.Event, groupIds)).ToArray();
        return await BuildResponsesAsync(account.OrganizationId, visible, cancellationToken,
            meeting => !string.IsNullOrWhiteSpace(meeting.VideoMeetingUrl) &&
                meeting.Status == "Published" && meeting.Event.StartsAt <= DateTimeOffset.UtcNow &&
                DateTimeOffset.UtcNow < meeting.Event.EndsAt);
    }

    /// <summary>Liefert eine Sitzungsanlage nur für veröffentlichte und freigegebene Sitzungen eines Mitglieds.</summary>
    public async Task<MeetingAttachmentContent?> GetMemberAttachmentAsync(
        Guid memberAccountId, Guid meetingId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var account = await dbContext.MemberAccounts.AsNoTracking().SingleAsync(item => item.MemberAccountId == memberAccountId, cancellationToken);
        var meeting = await dbContext.Meetings.AsNoTracking().Include(item => item.Event)
            .SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId && item.MeetingId == meetingId, cancellationToken);
        if (meeting is null || meeting.Status != "Published") return null;
        var groupIds = await ActiveGroupIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        if (!IsVisible(meeting.Event, groupIds)) return null;
        var attachment = await dbContext.MeetingAttachments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MeetingId == meetingId && item.MeetingAttachmentId == attachmentId, cancellationToken);
        return attachment is null ? null : ToContent(attachment);
    }

    /// <summary>Setzt Antworten, Beschlüsse und Anlagen für Sitzungsantworten zusammen.</summary>
    private async Task<IReadOnlyList<MeetingResponse>> BuildResponsesAsync(
        Guid organizationId, IReadOnlyList<Meeting> meetings, CancellationToken cancellationToken,
        Func<Meeting, bool>? includeVideoMeetingUrl = null)
    {
        if (meetings.Count == 0) return [];
        var meetingIds = meetings.Select(item => item.MeetingId).ToArray();
        var resolutions = await dbContext.Resolutions.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && meetingIds.Contains(item.MeetingId))
            .OrderBy(item => item.DecidedAt).ThenBy(item => item.ResolutionId).ToListAsync(cancellationToken);
        var agendaItems = await dbContext.MeetingAgendaItems.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && meetingIds.Contains(item.MeetingId))
            .OrderBy(item => item.SortOrder).ThenBy(item => item.AgendaItemId).ToListAsync(cancellationToken);
        var attachments = await dbContext.MeetingAttachments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && meetingIds.Contains(item.MeetingId))
            .Select(item => new MeetingAttachmentResponse(item.MeetingAttachmentId, item.MeetingId, item.FileName,
                item.ContentType, item.FileData.Length, item.UploadedAt))
            .ToListAsync(cancellationToken);
        return meetings.Select(meeting => ToResponse(meeting,
            resolutions.Where(item => item.MeetingId == meeting.MeetingId)
                .Select(item => new ResolutionResponse(item.ResolutionId, item.MeetingId, item.Text, item.Result, item.DecidedAt, item.AgendaItemId)).ToArray(),
            attachments.Where(item => item.MeetingId == meeting.MeetingId).OrderBy(item => item.UploadedAt).ToArray(),
            includeVideoMeetingUrl is null || includeVideoMeetingUrl(meeting) ? meeting.VideoMeetingUrl : null,
            includeVideoMeetingUrl is null || includeVideoMeetingUrl(meeting),
            agendaItems.Where(item => item.MeetingId == meeting.MeetingId)
                .Select(item => new MeetingAgendaItemResponse(item.AgendaItemId, item.Title, item.SortOrder, item.Minutes)).ToArray())).ToArray();
    }

    /// <summary>Löst einen Ortsnamen gegen die zentralen Orte der Organisation auf oder speichert ihn als abweichende Eingabe.</summary>
    private async Task<(Guid? LocationId, string? LocationText)> ResolveLocationAsync(
        Guid organizationId, string locationName, CancellationToken cancellationToken)
    {
        var text = locationName.Trim();
        if (text.Length > 200) throw new ArgumentException("LocationName cannot exceed 200 characters.");
        if (text.Length == 0) return (null, null);
        var normalized = text.ToLower();
        var match = await dbContext.Locations.AsNoTracking().Where(item =>
                item.OrganizationId == organizationId && item.Name.ToLower() == normalized)
            .OrderBy(item => item.LocationId)
            .Select(item => new { item.LocationId, item.Name }).FirstOrDefaultAsync(cancellationToken);
        return match is null ? (null, text) : (match.LocationId, null);
    }

    /// <summary>Prüft eine übergebene Ortskennung und liefert sie für die Verknüpfung zurück.</summary>
    private async Task<(Guid? LocationId, string? LocationText)> ResolveLocationByIdAsync(
        Guid organizationId, Guid? locationId, CancellationToken cancellationToken)
    {
        if (locationId is null) return (null, null);
        if (!await dbContext.Locations.AnyAsync(item => item.OrganizationId == organizationId && item.LocationId == locationId, cancellationToken))
            throw new ArgumentException("The selected location is not available in this organization.");
        return (locationId, null);
    }

    /// <summary>Prüft Text und Ergebnis eines Beschlusses.</summary>
    private static (string Text, string Result) ValidateResolution(ResolutionRequest request)
    {
        var text = request.Text?.Trim() ?? "";
        if (text.Length == 0 || text.Length > 5000) throw new ArgumentException("Text is required and cannot exceed 5000 characters.");
        var result = request.Result?.Trim() ?? "";
        if (result.Length == 0 || result.Length > 200) throw new ArgumentException("Result is required and cannot exceed 200 characters.");
        return (text, result);
    }

    /// <summary>Wandelt eine Sitzung in die API-Antwort um.</summary>
    private static MeetingResponse ToResponse(
        Meeting meeting, IReadOnlyList<ResolutionResponse> resolutions, IReadOnlyList<MeetingAttachmentResponse> attachments,
        string? videoMeetingUrl = null, bool includeVideoMeetingUrl = true,
        IReadOnlyList<MeetingAgendaItemResponse>? agendaItems = null) =>
        new(meeting.MeetingId, meeting.EventId, meeting.Event.Title, meeting.Event.Description,
            meeting.Event.StartsAt, meeting.Event.EndsAt, meeting.Event.LocationId,
            meeting.Event.Location?.Name ?? meeting.Event.LocationText,
            meeting.Event.Visibility, ReadGroupIds(meeting.Event.TargetGroupIds),
            agendaItems is { Count: > 0 } ? agendaItems.Select(item => item.Title).ToArray() : DeserializeAgenda(meeting.Agenda),
            meeting.Minutes, meeting.Status, meeting.PublishedAt,
            resolutions, attachments, includeVideoMeetingUrl ? (videoMeetingUrl ?? meeting.VideoMeetingUrl) : null,
            agendaItems ?? []);

    /// <summary>Prüft und normalisiert einen optionalen Videomeeting-Link.</summary>
    private static string? ValidateVideoMeetingUrl(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0) return null;
        if (trimmed.Length > 1000) throw new ArgumentException("VideoMeetingUrl cannot exceed 1000 characters.");
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            !((uri.Scheme == Uri.UriSchemeHttps) ||
              (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
            !string.IsNullOrEmpty(uri.UserInfo) || trimmed.Contains(' '))
            throw new ArgumentException("VideoMeetingUrl must be an absolute HTTPS address.");
        return trimmed;
    }

    /// <summary>Liest die gespeicherte Tagesordnung defensiv als Zeichenkettenliste.</summary>
    private static string[] DeserializeAgenda(string value)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Liest gespeicherte Gruppenkennungen ohne bei ungültigem Inhalt zu scheitern.</summary>
    private static IReadOnlyList<Guid> ReadGroupIds(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try
        {
            return JsonSerializer.Deserialize<Guid[]>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Ermittelt die aktuell gültigen Gruppen eines Mitglieds.</summary>
    private async Task<HashSet<Guid>> ActiveGroupIdsAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ids = await dbContext.GroupAssignments.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId &&
            (item.ValidFrom == null || item.ValidFrom <= today) &&
            (item.ValidUntil == null || item.ValidUntil >= today)).Select(item => item.GroupId).ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    /// <summary>Prüft, ob ein Termin für die übergebenen Gruppen sichtbar ist.</summary>
    private static bool IsVisible(Event item, HashSet<Guid> groupIds)
    {
        if (item.Visibility is "Public" or "Internal") return true;
        if (item.Visibility != "Group") return false;
        return ReadGroupIds(item.TargetGroupIds).Any(groupIds.Contains);
    }

    /// <summary>Liefert den abrufbaren Inhalt einer Sitzungsanlage.</summary>
    private static MeetingAttachmentContent ToContent(MeetingAttachment attachment) =>
        new(attachment.MeetingAttachmentId, attachment.MeetingId, attachment.FileName, attachment.ContentType, attachment.FileData);

    /// <summary>Kürzt leere optionale Zeichenketten auf null.</summary>
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Ergänzt einen Änderungsprotokolleintrag mit dem ausführenden Administrationskonto.</summary>
    private void AddAudit(
        Guid organizationId, Guid actorId, Guid entityId, string action, string summary, string entityType = "Meeting") =>
        dbContext.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = entityType, EntityId = entityId, Action = action,
            OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = summary
        });
}
