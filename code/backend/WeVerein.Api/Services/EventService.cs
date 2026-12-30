using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Meldet einen Konflikt bei der Teilnahmeantwort, etwa ausgeschöpfter Kapazität.</summary>
public sealed class EventConflictException(string message) : Exception(message);

/// <summary>Verwaltet Termine, Teilnahmen und Orte innerhalb einer Organisation.</summary>
public sealed class EventService(WeVereinDbContext db, PushTransport? push = null) : IEventService
{
    /// <summary>Liefert die Termine der Organisation gefiltert und seitenweise zurück.</summary>
    public async Task<EventListResponse> GetEventsAsync(Guid organizationId, EventQuery query, CancellationToken cancellationToken)
    {
        var events = db.Events.AsNoTracking().Where(item => item.OrganizationId == organizationId);
        if (query.StartsAfter is { } startsAfter)
            events = events.Where(item => item.StartsAt >= startsAfter.ToUniversalTime());
        if (query.StartsBefore is { } startsBefore)
            events = events.Where(item => item.StartsAt <= startsBefore.ToUniversalTime());
        if (query.OverlapsFrom is { } overlapFrom && query.OverlapsUntil is { } overlapUntil)
        {
            var from = overlapFrom.ToUniversalTime();
            var until = overlapUntil.ToUniversalTime();
            events = events.Where(item => item.StartsAt < until &&
                (item.EndsAt > from || (item.StartsAt == item.EndsAt && item.StartsAt >= from)));
        }
        if (!string.IsNullOrWhiteSpace(query.Visibility))
            events = events.Where(item => item.Visibility == query.Visibility);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            // SQLite lower() behandelt Umlaute nicht; der Vergleich erfolgt daher nach den
            // Zeitraum- und Organisationsfiltern mit .NETs Unicode-fähigem Vergleich.
            var term = query.Search.Trim();
            var candidates = await events.Select(item => new
            {
                item.EventId, item.Title, item.Description,
                Place = item.Location != null ? item.Location.Name : item.LocationText
            }).ToListAsync(cancellationToken);
            var matchingIds = candidates.Where(item => item.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (item.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.Place?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                .Select(item => item.EventId).ToArray();
            events = events.Where(item => matchingIds.Contains(item.EventId));
        }

        var total = await events.CountAsync(cancellationToken);
        var items = await events.Include(item => item.Location)
            .OrderBy(item => item.StartsAt).ThenBy(item => item.EventId)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var counts = await LoadCountsAsync(organizationId, items.Select(item => item.EventId).ToArray(), cancellationToken);
        var timeZone = await GetTimeZoneAsync(organizationId, cancellationToken);
        return new EventListResponse(items.Select(item => ToResponse(item, counts)).ToArray(), total, timeZone);
    }

    /// <summary>Liefert einen einzelnen Termin der Organisation.</summary>
    public async Task<EventResponse?> GetEventAsync(Guid organizationId, Guid eventId, CancellationToken cancellationToken)
    {
        var item = await db.Events.AsNoTracking().Include(entry => entry.Location)
            .SingleOrDefaultAsync(entry => entry.OrganizationId == organizationId && entry.EventId == eventId, cancellationToken);
        if (item is null) return null;
        var counts = await LoadCountsAsync(organizationId, [item.EventId], cancellationToken);
        return ToResponse(item, counts);
    }

    /// <summary>Legt einen Termin an und protokolliert die Veröffentlichung.</summary>
    public async Task<EventResponse> CreateEventAsync(
        Guid organizationId, Guid actorId, EventRequest request, CancellationToken cancellationToken)
    {
        var (title, description, startsAt, endsAt, visibility, targetGroups, capacity, locationId, locationText) =
            await NormalizeAndValidateAsync(organizationId, request, cancellationToken);
        var item = new Event
        {
            EventId = Guid.NewGuid(), OrganizationId = organizationId, Title = title, Description = description,
            StartsAt = startsAt, EndsAt = endsAt, LocationId = locationId, LocationText = locationText, Visibility = visibility,
            TargetGroupIds = JsonSerializer.Serialize(targetGroups), Capacity = capacity, OrganizerId = actorId
        };
        db.Events.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        AddAudit(organizationId, actorId, item.EventId, "EventCreated", "Termin veröffentlicht.");
        await db.SaveChangesAsync(cancellationToken);
        await db.Entry(item).Reference(entry => entry.Location).LoadAsync(cancellationToken);
        var counts = await LoadCountsAsync(organizationId, [item.EventId], cancellationToken);
        return ToResponse(item, counts);
    }

    /// <summary>Speichert Absage, Audit und Hinweise gemeinsam und nur einmal.</summary>
    public async Task<bool> CancelAsync(Guid organizationId, Guid actorId, Guid eventId, CancelEventRequest request, CancellationToken ct)
    {
        if (!request.Confirmed || request.Reason?.Length > 500)
            throw new ArgumentException("Bitte bestätigen Sie die Absage. Der Grund darf höchstens 500 Zeichen enthalten.");
        var item = await db.Events.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.EventId == eventId, ct);
        if (item is null) return false;
        if (item.CancelledAt != null) return true;
        if (item.EndsAt <= DateTimeOffset.UtcNow) throw new ArgumentException("Der Termin ist bereits beendet.");
        item.CancelledAt = DateTimeOffset.UtcNow;
        item.CancellationReason = request.Reason?.Trim();
        await EventNotices.CreateAsync(db, item, "Cancelled", "", push, ct);
        AddAudit(organizationId, actorId, eventId, "EventCancelled", "Termin abgesagt.");
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Löscht einen bestätigten Termin samt Teilnahmen, Einladungen, Hinweisen und Push-Aufträgen.</summary>
    public async Task<bool> DeleteEventAsync(
        Guid organizationId, Guid actorId, Guid eventId, bool confirmed, CancellationToken cancellationToken)
    {
        if (!confirmed) throw new ArgumentException("Das Löschen des Termins muss ausdrücklich bestätigt werden.");
        var item = await db.Events.SingleOrDefaultAsync(entry =>
            entry.OrganizationId == organizationId && entry.EventId == eventId, cancellationToken);
        if (item is null) return false;
        if (await db.Meetings.AnyAsync(meeting =>
                meeting.OrganizationId == organizationId && meeting.EventId == eventId, cancellationToken))
            throw new InvalidOperationException("Der Termin ist mit einer Sitzung verknüpft und kann nicht gelöscht werden.");
        var notices = await db.EventNotices
            .Where(notice => notice.OrganizationId == organizationId && notice.EventId == eventId)
            .ToListAsync(cancellationToken);
        var noticeIds = notices.Select(notice => notice.EventNoticeId).ToArray();
        var deliveries = await db.PushDeliveries
            .Where(delivery => noticeIds.Contains(delivery.EventNoticeId))
            .ToListAsync(cancellationToken);
        db.PushDeliveries.RemoveRange(deliveries);
        db.EventNotices.RemoveRange(notices);
        var invitations = await db.EventInvitations
            .Where(invitation => invitation.OrganizationId == organizationId && invitation.EventId == eventId)
            .ToListAsync(cancellationToken);
        var invitationIds = invitations.Select(invitation => invitation.EventInvitationId).ToArray();
        var recipients = await db.EventInvitationRecipients
            .Where(recipient => invitationIds.Contains(recipient.EventInvitationId))
            .ToListAsync(cancellationToken);
        db.EventInvitationRecipients.RemoveRange(recipients);
        db.EventInvitations.RemoveRange(invitations);
        var participations = await db.EventParticipations
            .Where(participation => participation.OrganizationId == organizationId && participation.EventId == eventId)
            .ToListAsync(cancellationToken);
        db.EventParticipations.RemoveRange(participations);
        db.Events.Remove(item);
        AddAudit(organizationId, actorId, eventId, "EventDeleted", "Termin gelöscht.");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Aktualisiert einen Termin vollständig und protokolliert geänderte Felder.</summary>
    public async Task<EventResponse?> UpdateEventAsync(
        Guid organizationId, Guid actorId, Guid eventId, EventRequest request, CancellationToken cancellationToken)
    {
        var item = await db.Events.Include(entry => entry.Location)
            .SingleOrDefaultAsync(entry => entry.OrganizationId == organizationId && entry.EventId == eventId, cancellationToken);
        if (item is null) return null;
        if (item.CancelledAt != null) throw new ArgumentException("Der Termin wurde abgesagt.");
        var previous = (item.StartsAt, item.EndsAt, Place: item.Location?.Name ?? item.LocationText);
        var (title, description, startsAt, endsAt, visibility, targetGroups, capacity, locationId, locationText) =
            await NormalizeAndValidateAsync(organizationId, request, cancellationToken);
        var changed = new List<string>();
        if (item.Title != title) { item.Title = title; changed.Add("Title"); }
        if (item.Description != description) { item.Description = description; changed.Add("Description"); }
        if (item.StartsAt != startsAt) { item.StartsAt = startsAt; changed.Add("StartsAt"); }
        if (item.EndsAt != endsAt) { item.EndsAt = endsAt; changed.Add("EndsAt"); }
        if (item.LocationId != locationId) { item.LocationId = locationId; changed.Add("LocationId"); }
        if (item.LocationText != locationText) { item.LocationText = locationText; changed.Add("LocationName"); }
        if (item.Visibility != visibility) { item.Visibility = visibility; changed.Add("Visibility"); }
        var serializedGroups = JsonSerializer.Serialize(targetGroups);
        if (item.TargetGroupIds != serializedGroups) { item.TargetGroupIds = serializedGroups; changed.Add("TargetGroupIds"); }
        if (item.Capacity != capacity) { item.Capacity = capacity; changed.Add("Capacity"); }
        if (item.OrganizerId is null) item.OrganizerId = actorId;
        if (changed.Count > 0)
        {
            if (changed.Any(field => field is "StartsAt" or "EndsAt" or "LocationId" or "LocationName"))
            {
                var place = locationId == null ? locationText : await db.Locations.Where(x => x.LocationId == locationId && x.OrganizationId == organizationId)
                    .Select(x => x.Name).SingleAsync(cancellationToken);
                var changes = new List<string>();
                var zone = await GetTimeZoneAsync(organizationId, cancellationToken);
                if (previous.StartsAt != startsAt) changes.Add($"Beginn: {EventInvitationService.FormatLocal(previous.StartsAt, zone)} → {EventInvitationService.FormatLocal(startsAt, zone)}");
                if (previous.EndsAt != endsAt) changes.Add($"Ende: {EventInvitationService.FormatLocal(previous.EndsAt, zone)} → {EventInvitationService.FormatLocal(endsAt, zone)}");
                if (previous.Place != place) changes.Add($"Ort: {previous.Place ?? "–"} → {place ?? "–"}");
                if (changes.Count > 0 && previous.EndsAt > DateTimeOffset.UtcNow)
                    await EventNotices.CreateAsync(db, item, "Changed", string.Join(" · ", changes), push, cancellationToken);
            }
            AddAudit(organizationId, actorId, item.EventId, "EventUpdated", $"Termin geändert: {string.Join(", ", changed)}");
            await db.SaveChangesAsync(cancellationToken);
        }
        await db.Entry(item).Reference(entry => entry.Location).LoadAsync(cancellationToken);
        var counts = await LoadCountsAsync(organizationId, [item.EventId], cancellationToken);
        return ToResponse(item, counts);
    }

    /// <summary>Liefert Teilnehmerübersicht und Statusfilter eines Termins.</summary>
    public async Task<EventParticipationListResponse?> GetParticipationsAsync(
        Guid organizationId, Guid eventId, string? status, CancellationToken cancellationToken)
    {
        if (status is not (null or "" or "Confirmed" or "Declined"))
            throw new ArgumentException("Der Teilnahmestatus ist ungültig.");
        var item = await db.Events.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.OrganizationId == organizationId && entry.EventId == eventId, cancellationToken);
        if (item is null) return null;
        var rows = await (from participation in db.EventParticipations.AsNoTracking()
            join member in db.Members.AsNoTracking()
                on new { participation.OrganizationId, participation.MemberId }
                equals new { member.OrganizationId, member.MemberId }
            where participation.OrganizationId == organizationId && participation.EventId == eventId
            select new { participation, member.FirstName, member.LastName, member.CompanyName }).ToListAsync(cancellationToken);
        var items = rows
            .Where(row => string.IsNullOrEmpty(status) || row.participation.Status == status)
            .OrderBy(row => DisplayName(row.FirstName, row.LastName, row.CompanyName))
            .Select(row => new EventParticipationResponse(row.participation.EventParticipationId, row.participation.EventId,
                row.participation.MemberId, DisplayName(row.FirstName, row.LastName, row.CompanyName),
                row.participation.Status, row.participation.RespondedAt)).ToArray();
        return new EventParticipationListResponse(eventId, item.Capacity,
            rows.Count(row => row.participation.Status == "Confirmed"),
            rows.Count(row => row.participation.Status == "Declined"), items);
    }

    /// <summary>Speichert genau eine Teilnahmeantwort je Mitglied und Termin mit Kapazitätsprüfung.</summary>
    public async Task<EventParticipationResponse> SaveParticipationAsync(
        Guid organizationId, Guid eventId, Guid memberId, string status, Guid? actorId, CancellationToken cancellationToken)
    {
        if (status is not ("Confirmed" or "Declined"))
            throw new ArgumentException("Status must be Confirmed or Declined.");
        var item = await db.Events.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.OrganizationId == organizationId && entry.EventId == eventId, cancellationToken);
        if (item is null) throw new KeyNotFoundException("Der Termin wurde nicht gefunden.");
        if (item.CancelledAt != null) throw new EventConflictException("Der Termin wurde abgesagt.");
        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(entry =>
            entry.OrganizationId == organizationId && entry.MemberId == memberId && !entry.IsDeleted, cancellationToken);
        if (member is null) throw new KeyNotFoundException("Das Mitglied wurde nicht gefunden.");
        var existing = await db.EventParticipations.SingleOrDefaultAsync(entry =>
            entry.OrganizationId == organizationId && entry.EventId == eventId && entry.MemberId == memberId, cancellationToken);
        if (status == "Confirmed" && item.Capacity is { } capacity)
        {
            var confirmedOthers = await db.EventParticipations.CountAsync(entry =>
                entry.OrganizationId == organizationId && entry.EventId == eventId && entry.Status == "Confirmed" &&
                entry.MemberId != memberId, cancellationToken);
            if (confirmedOthers >= capacity)
                throw new EventConflictException("Die Kapazität des Termins ist ausgeschöpft.");
        }
        if (existing is null)
        {
            existing = new EventParticipation
            {
                EventParticipationId = Guid.NewGuid(), OrganizationId = organizationId, EventId = eventId,
                MemberId = memberId, Status = status, RespondedAt = DateTimeOffset.UtcNow
            };
            db.EventParticipations.Add(existing);
        }
        else
        {
            existing.Status = status;
            existing.RespondedAt = DateTimeOffset.UtcNow;
        }
        if (actorId is { } actor)
            AddAudit(organizationId, actor, eventId, "ParticipationChanged", "Teilnahmeantwort geändert.");
        await db.SaveChangesAsync(cancellationToken);
        return new EventParticipationResponse(existing.EventParticipationId, eventId, memberId,
            DisplayName(member.FirstName, member.LastName, member.CompanyName), existing.Status, existing.RespondedAt);
    }

    /// <summary>Liefert dem angemeldeten Mitglied sichtbare Termine und die Termine seiner bestätigten Kursbuchungen.</summary>
    public async Task<IReadOnlyList<MemberEventResponse>> GetMemberEventsAsync(Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await db.MemberAccounts.AsNoTracking().SingleAsync(item => item.MemberAccountId == memberAccountId, cancellationToken);
        var events = await db.Events.AsNoTracking().Include(item => item.Location)
            .Where(item => item.OrganizationId == account.OrganizationId)
            .OrderBy(item => item.StartsAt).ThenBy(item => item.EventId).ToListAsync(cancellationToken);
        var groupIds = await ActiveGroupIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        var responses = await db.EventParticipations.AsNoTracking()
            .Where(item => item.OrganizationId == account.OrganizationId && item.MemberId == account.MemberId)
            .ToDictionaryAsync(item => item.EventId, item => item.Status, cancellationToken);
        var counts = await LoadCountsAsync(account.OrganizationId, events.Select(item => item.EventId).ToArray(), cancellationToken);
        var eventItems = events.Where(item => IsVisible(item, groupIds))
            .Select(item => ToMemberResponse(item, counts, responses.GetValueOrDefault(item.EventId)));
        var courseItems = await LoadMemberCourseSessionsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        return eventItems.Concat(courseItems)
            .OrderBy(item => item.StartsAt).ThenBy(item => item.EventId).ToArray();
    }

    /// <summary>Erzeugt die iCalendar-Datei für einen in der Terminübersicht sichtbaren Termin oder Kurstermin.</summary>
    public async Task<MemberCalendarFile?> GetMemberCalendarAsync(
        Guid memberAccountId, Guid eventId, CancellationToken cancellationToken)
    {
        var visible = await GetMemberEventsAsync(memberAccountId, cancellationToken);
        var item = visible.FirstOrDefault(entry => entry.EventId == eventId);
        if (item is null || item.CancelledAt != null) return null;
        var location = string.Join(", ", new[] { item.LocationName, item.LocationAddress }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
        var content = CalendarFile.Build(item.EventId, item.Title, item.Description, item.StartsAt, item.EndsAt,
            location, "PUBLISH");
        return new MemberCalendarFile(content, CalendarFile.SanitizeFileName(item.Title) + ".ics");
    }

    /// <summary>Prüft Sichtbarkeit und speichert die Teilnahmeantwort eines Mitglieds.</summary>
    public async Task<MemberEventResponse> RespondToEventAsync(Guid memberAccountId, Guid eventId, string status, CancellationToken cancellationToken)
    {
        if (status is not ("Confirmed" or "Declined"))
            throw new ArgumentException("Status must be Confirmed or Declined.");
        var account = await db.MemberAccounts.AsNoTracking().SingleAsync(item => item.MemberAccountId == memberAccountId, cancellationToken);
        var item = await db.Events.AsNoTracking().Include(entry => entry.Location)
            .SingleOrDefaultAsync(entry => entry.OrganizationId == account.OrganizationId && entry.EventId == eventId, cancellationToken);
        var groupIds = await ActiveGroupIdsAsync(account.OrganizationId, account.MemberId, cancellationToken);
        if (item is null || !IsVisible(item, groupIds))
            throw new KeyNotFoundException("Der Termin wurde nicht gefunden.");
        await SaveParticipationAsync(account.OrganizationId, eventId, account.MemberId, status, null, cancellationToken);
        var counts = await LoadCountsAsync(account.OrganizationId, [eventId], cancellationToken);
        return ToMemberResponse(item, counts, status);
    }

    /// <summary>Liefert die Gruppen der Organisation für die Sichtbarkeitsauswahl.</summary>
    public async Task<IReadOnlyList<GroupOptionResponse>> GetGroupsAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Groups.AsNoTracking()
            .Where(group => group.OrganizationId == organizationId && !group.IsDeleted)
            .OrderBy(group => group.Name).Select(group => new GroupOptionResponse(group.GroupId, group.Name))
            .ToListAsync(cancellationToken);

    /// <summary>Listet die Orte und Räume der Organisation.</summary>
    public async Task<IReadOnlyList<LocationResponse>> GetLocationsAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Locations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name).Select(item => ToResponse(item)).ToListAsync(cancellationToken);

    /// <summary>Legt einen Ort nach serverseitiger Prüfung an.</summary>
    public async Task<LocationResponse> CreateLocationAsync(
        Guid organizationId, Guid actorId, LocationRequest request, CancellationToken cancellationToken)
    {
        var name = NormalizeLocation(request);
        var item = new Location
        {
            LocationId = Guid.NewGuid(), OrganizationId = organizationId, Name = name,
            Address = Normalize(request.Address), Capacity = request.Capacity,
            IsBookable = request.IsBookable ?? true, IsActive = request.IsActive ?? true
        };
        db.Locations.Add(item);
        AddAudit(organizationId, actorId, item.LocationId, "LocationCreated", "Ort angelegt.");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(item);
    }

    /// <summary>Aktualisiert einen Ort der Organisation.</summary>
    public async Task<LocationResponse?> UpdateLocationAsync(
        Guid organizationId, Guid actorId, Guid locationId, LocationRequest request, CancellationToken cancellationToken)
    {
        var item = await db.Locations.SingleOrDefaultAsync(location =>
            location.OrganizationId == organizationId && location.LocationId == locationId, cancellationToken);
        if (item is null) return null;
        if (request.Name is not null) item.Name = NormalizeLocation(request);
        if (request.Address is not null) item.Address = Normalize(request.Address);
        if (request.Capacity is not null) item.Capacity = request.Capacity;
        if (request.IsBookable is { } bookable) item.IsBookable = bookable;
        if (request.IsActive is { } active) item.IsActive = active;
        AddAudit(organizationId, actorId, item.LocationId, "LocationUpdated", "Ort geändert.");
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(item);
    }

    /// <summary>Normalisiert einen Termin und prüft Sichtbarkeitsgruppen sowie Ort.</summary>
    private async Task<(string Title, string? Description, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
        string Visibility, IReadOnlyList<Guid> TargetGroupIds, int? Capacity, Guid? LocationId, string? LocationText)>
        NormalizeAndValidateAsync(
        Guid organizationId, EventRequest request, CancellationToken cancellationToken)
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
        var (locationId, locationText) = await ResolveLocationAsync(
            organizationId, request.LocationId, request.LocationName, cancellationToken);
        var targetGroupIds = visibility == "Group"
            ? (request.TargetGroupIds ?? []).Where(id => id != Guid.Empty).Distinct().ToArray()
            : [];
        if (visibility == "Group")
        {
            if (targetGroupIds.Length == 0) throw new ArgumentException("Group visibility requires at least one target group.");
            var validCount = await db.Groups.CountAsync(group => group.OrganizationId == organizationId &&
                !group.IsDeleted && targetGroupIds.Contains(group.GroupId), cancellationToken);
            if (validCount != targetGroupIds.Length) throw new ArgumentException("One or more target groups are not available in this organization.");
        }
        return (title, description, startsAt, endsAt, visibility, targetGroupIds, request.Capacity, locationId, locationText);
    }

    /// <summary>Löst einen eingegebenen Ortsnamen gegen die zentralen Orte der Organisation auf oder speichert ihn als abweichenden Text.</summary>
    private async Task<(Guid? LocationId, string? LocationText)> ResolveLocationAsync(
        Guid organizationId, Guid? locationId, string? locationName, CancellationToken cancellationToken)
    {
        if (locationName is not null)
        {
            var text = locationName.Trim();
            if (text.Length > 200) throw new ArgumentException("LocationName cannot exceed 200 characters.");
            if (text.Length == 0) return (null, null);
            var normalized = text.ToLower();
            var match = await db.Locations.AsNoTracking().Where(item =>
                    item.OrganizationId == organizationId && item.Name.ToLower() == normalized)
                .OrderBy(item => item.LocationId)
                .Select(item => new { item.LocationId, item.Name }).FirstOrDefaultAsync(cancellationToken);
            return match is null ? (null, text) : (match.LocationId, null);
        }
        if (locationId is { } id)
        {
            if (!await db.Locations.AnyAsync(item => item.OrganizationId == organizationId && item.LocationId == id, cancellationToken))
                throw new ArgumentException("The selected location is not available in this organization.");
            return (id, null);
        }
        return (null, null);
    }

    /// <summary>Lädt bestätigte und abgesagte Teilnahmeanzahlen je Termin.</summary>
    private async Task<Dictionary<Guid, (int Confirmed, int Declined)>> LoadCountsAsync(
        Guid organizationId, Guid[] eventIds, CancellationToken cancellationToken)
    {
        if (eventIds.Length == 0) return [];
        var rows = await db.EventParticipations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && eventIds.Contains(item.EventId))
            .GroupBy(item => new { item.EventId, item.Status })
            .Select(group => new { group.Key.EventId, group.Key.Status, Count = group.Count() })
            .ToListAsync(cancellationToken);
        return eventIds.ToDictionary(id => id, id => (
            rows.Where(row => row.EventId == id && row.Status == "Confirmed").Sum(row => row.Count),
            rows.Where(row => row.EventId == id && row.Status == "Declined").Sum(row => row.Count)));
    }

    /// <summary>Lädt die Kurstermine aller bestätigten Kursbuchungen eines Mitglieds als Mitgliedertermine.</summary>
    private async Task<IReadOnlyList<MemberEventResponse>> LoadMemberCourseSessionsAsync(
        Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var rows = await (from enrollment in db.CourseEnrollments.AsNoTracking()
            join course in db.Courses.AsNoTracking()
                on new { enrollment.OrganizationId, enrollment.CourseId } equals new { course.OrganizationId, course.CourseId }
            join session in db.CourseSessions.AsNoTracking()
                on new { course.OrganizationId, course.CourseId } equals new { session.OrganizationId, session.CourseId }
            where enrollment.OrganizationId == organizationId && enrollment.MemberId == memberId &&
                  enrollment.Status == "Confirmed"
            select new { session, course }).ToListAsync(cancellationToken);
        if (rows.Count == 0) return [];
        var locationIds = rows.Where(row => row.course.LocationId is not null)
            .Select(row => row.course.LocationId!.Value).Distinct().ToArray();
        var locations = locationIds.Length == 0
            ? new Dictionary<Guid, Location>()
            : await db.Locations.AsNoTracking().Where(item =>
                    item.OrganizationId == organizationId && locationIds.Contains(item.LocationId))
                .ToDictionaryAsync(item => item.LocationId, cancellationToken);
        return rows.Select(row =>
        {
            Location? location = null;
            if (row.course.LocationId is { } locationId) locations.TryGetValue(locationId, out location);
            var title = string.IsNullOrWhiteSpace(row.session.Title)
                ? row.course.Title
                : $"{row.course.Title} – {row.session.Title.Trim()}";
            return new MemberEventResponse(row.session.CourseSessionId, title, row.course.Description,
                row.session.StartsAt, row.session.EndsAt, location?.Name ?? row.course.LocationText, location?.Address,
                null, 0, 0, "Internal", "Confirmed", "Course");
        }).ToList();
    }

    /// <summary>Ermittelt die aktuell gültigen Gruppen eines Mitglieds.</summary>
    internal async Task<HashSet<Guid>> ActiveGroupIdsAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ids = await db.GroupAssignments.AsNoTracking().Where(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId &&
            (item.ValidFrom == null || item.ValidFrom <= today) &&
            (item.ValidUntil == null || item.ValidUntil >= today)).Select(item => item.GroupId).ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    /// <summary>Prüft, ob ein Termin für die übergebenen Gruppen sichtbar ist.</summary>
    internal static bool IsVisible(Event item, HashSet<Guid> groupIds)
    {
        if (item.Visibility is "Public" or "Internal") return true;
        if (item.Visibility != "Group") return false;
        return ReadGroupIds(item.TargetGroupIds).Any(groupIds.Contains);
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

    /// <summary>Lädt die Zeitzone der Organisation für die Anzeige.</summary>
    private async Task<string> GetTimeZoneAsync(Guid organizationId, CancellationToken cancellationToken) =>
        await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleOrDefaultAsync(cancellationToken) ?? "UTC";

    /// <summary>Formatiert den Anzeigenamen eines Mitglieds.</summary>
    private static string DisplayName(string? firstName, string? lastName, string? companyName) =>
        !string.IsNullOrWhiteSpace(companyName) ? companyName :
        string.Join(" ", new[] { firstName, lastName }.Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } name
            ? name : "Ohne Namen";

    /// <summary>Kürzt leere optionale Zeichenketten auf null.</summary>
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Prüft und normalisiert einen Ortsnamen.</summary>
    private static string NormalizeLocation(LocationRequest request)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > 200) throw new ArgumentException("Name is required and cannot exceed 200 characters.");
        if (request.Address?.Trim().Length > 500) throw new ArgumentException("Address cannot exceed 500 characters.");
        if (request.Capacity is <= 0) throw new ArgumentException("Capacity must be positive.");
        return name;
    }

    /// <summary>Wandelt einen Termin in die administrative API-Antwort um.</summary>
    private static EventResponse ToResponse(Event item, Dictionary<Guid, (int Confirmed, int Declined)> counts)
    {
        var count = counts.GetValueOrDefault(item.EventId);
        return new EventResponse(item.EventId, item.Title, item.StartsAt, item.EndsAt, item.Description,
            item.LocationId, item.Location?.Name ?? item.LocationText, item.Visibility, ReadGroupIds(item.TargetGroupIds),
            item.Capacity, item.OrganizerId, count.Confirmed, count.Declined, item.CancelledAt, item.CancellationReason);
    }

    /// <summary>Wandelt einen Termin in die Mitgliederansicht um.</summary>
    private static MemberEventResponse ToMemberResponse(
        Event item, Dictionary<Guid, (int Confirmed, int Declined)> counts, string? ownStatus)
    {
        var count = counts.GetValueOrDefault(item.EventId);
        return new MemberEventResponse(item.EventId, item.Title, item.Description, item.StartsAt, item.EndsAt,
            item.Location?.Name ?? item.LocationText, item.Location?.Address, item.Capacity, count.Confirmed, count.Declined,
            item.Visibility, ownStatus, "Event", item.CancelledAt, item.CancellationReason);
    }

    /// <summary>Wandelt einen Ort in die API-Antwort um.</summary>
    private static LocationResponse ToResponse(Location item) =>
        new(item.LocationId, item.Name, item.Address, item.Capacity, item.IsBookable, item.IsActive);

    /// <summary>Ergänzt einen Änderungsprotokolleintrag mit dem ausführenden Administrationskonto.</summary>
    private void AddAudit(Guid organizationId, Guid actorId, Guid entityId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId, AdministratorId = actorId,
            EntityType = action.StartsWith("Location", StringComparison.Ordinal) ? "Location" : "Event",
            EntityId = entityId, Action = action, OccurredAt = DateTimeOffset.UtcNow, ChangeSummary = summary
        });
}
