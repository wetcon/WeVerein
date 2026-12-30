using WeVerein.Api.Contracts;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet Termine, Teilnahmen und Sichtbarkeitsgruppen innerhalb der berechtigten Organisation.</summary>
[ApiController]
[Authorize(Policy = "MeetingsRead")]
[Route("api/events")]
public sealed class EventsController(IEventService events) : ControllerBase
{
    /// <summary>Gibt die Termine der Organisation gefiltert und seitenweise zurück.</summary>
    [HttpGet]
    public async Task<ActionResult<EventListResponse>> GetEvents([FromQuery] EventQuery query, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        if (query.Page < 1 || query.PageSize is < 1 or > 100 ||
            (long)(query.Page - 1) * query.PageSize > int.MaxValue)
            ModelState.AddModelError(nameof(query.Page), "Page must be positive and PageSize must be between 1 and 100.");
        if (query.Visibility is not (null or "" or "Public" or "Internal" or "Group"))
            ModelState.AddModelError(nameof(query.Visibility), "Visibility must be Public, Internal or Group.");
        if (query.StartsAfter is { } after && query.StartsBefore is { } before && after > before)
            ModelState.AddModelError(nameof(query.StartsBefore), "StartsBefore must not be earlier than StartsAfter.");
        if ((query.OverlapsFrom is null) != (query.OverlapsUntil is null) ||
            (query.OverlapsFrom is { } from && query.OverlapsUntil is { } until && from >= until))
            ModelState.AddModelError(nameof(query.OverlapsUntil), "OverlapsFrom and OverlapsUntil must define a non-empty range.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        return Ok(await events.GetEventsAsync(organizationId, query, cancellationToken));
    }

    /// <summary>Liefert die Gruppen der Organisation für die Auswahl einer Zielgruppe.</summary>
    [HttpGet("groups")]
    public async Task<ActionResult<IReadOnlyList<GroupOptionResponse>>> GetGroups(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await events.GetGroupsAsync(organizationId, cancellationToken));
    }

    /// <summary>Gibt einen einzelnen Termin der Organisation zurück.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EventResponse>> GetEvent(Guid id, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var item = await events.GetEventAsync(organizationId, id, cancellationToken);
        return item is null ? NotFound() : Ok(item);
    }

    /// <summary>Erstellt einen Termin für die Organisation des angemeldeten Kontos.</summary>
    [HttpPost]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<EventResponse>> CreateEvent(EventRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Validate(request);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var created = await events.CreateEventAsync(organizationId, actorId, request, cancellationToken);
            return CreatedAtAction(nameof(GetEvent), new { id = created.EventId }, created);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Bestätigt die Absage für den ausgewählten Termin.</summary>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<IActionResult> Cancel(Guid id, CancelEventRequest request, CancellationToken ct)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try { return await events.CancelAsync(organizationId, actorId, id, request, ct) ? NoContent() : NotFound(); }
        catch (ArgumentException error) { return BadRequest(new { message = error.Message }); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException) { return Conflict(); }
    }

    /// <summary>Löscht einen Termin nach ausdrücklicher Bestätigung samt abhängiger Daten.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<IActionResult> DeleteEvent(Guid id, [FromQuery] bool confirmed, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        try
        {
            return await events.DeleteEventAsync(organizationId, actorId, id, confirmed, cancellationToken)
                ? NoContent()
                : NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            return Conflict();
        }
    }

    /// <summary>Aktualisiert einen Termin der Organisation.</summary>
    [HttpPatch("{id:guid}")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<EventResponse>> UpdateEvent(Guid id, EventRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Validate(request);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var updated = await events.UpdateEventAsync(organizationId, actorId, id, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException) { return Conflict(); }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Liefert die Teilnehmerübersicht eines Termins optional nach Status gefiltert.</summary>
    [HttpGet("{id:guid}/participations")]
    public async Task<ActionResult<EventParticipationListResponse>> GetParticipations(
        Guid id, [FromQuery] string? status, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        try
        {
            var result = await events.GetParticipationsAsync(organizationId, id, status, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(status), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Speichert eine Teilnahmeantwort eines Mitglieds im Namen der Administration.</summary>
    [HttpPost("{id:guid}/participations")]
    [Authorize(Policy = "MeetingsWrite")]
    public async Task<ActionResult<EventParticipationResponse>> SaveParticipation(
        Guid id, EventParticipationRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.MemberId is null || request.MemberId == Guid.Empty)
            ModelState.AddModelError(nameof(request.MemberId), "MemberId is required.");
        if (request.Status is not ("Confirmed" or "Declined"))
            ModelState.AddModelError(nameof(request.Status), "Status must be Confirmed or Declined.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            return Ok(await events.SaveParticipationAsync(organizationId, id, request.MemberId!.Value,
                request.Status!, actorId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (EventConflictException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = exception.Message });
        }
    }

    /// <summary>Prüft Pflichtfelder, Zeitraum und zulässige Optionen eines Termins.</summary>
    private void Validate(EventRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200)
            ModelState.AddModelError(nameof(request.Title), "Title is required and cannot exceed 200 characters.");
        if (request.StartsAt is null)
            ModelState.AddModelError(nameof(request.StartsAt), "StartsAt is required.");
        if (request.EndsAt is null)
            ModelState.AddModelError(nameof(request.EndsAt), "EndsAt is required.");
        else if (request.StartsAt is { } start && request.EndsAt < start)
            ModelState.AddModelError(nameof(request.EndsAt), "EndsAt cannot be earlier than StartsAt.");
        if (request.Description?.Length > 5000)
            ModelState.AddModelError(nameof(request.Description), "Description cannot exceed 5000 characters.");
        if (request.Visibility is not null && request.Visibility is not ("Public" or "Internal" or "Group"))
            ModelState.AddModelError(nameof(request.Visibility), "Visibility must be Public, Internal or Group.");
        if (request.Capacity is <= 0)
            ModelState.AddModelError(nameof(request.Capacity), "Capacity must be positive.");
    }
}

/// <summary>Verwaltet die mit Terminen verknüpfbaren Orte und Räume der Organisation.</summary>
[ApiController]
[Authorize(Policy = "LocationsRead")]
[Route("api/locations")]
public sealed class LocationsController(IEventService events) : ControllerBase
{
    /// <summary>Listet die Orte der Organisation.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LocationResponse>>> List(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        return Ok(await events.GetLocationsAsync(organizationId, cancellationToken));
    }

    /// <summary>Legt einen Ort mit erforderlichem Namen an.</summary>
    [HttpPost]
    [Authorize(Policy = "LocationsWrite")]
    public async Task<ActionResult<LocationResponse>> Create(LocationRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Validate(request, requireName: true);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            return Ok(await events.CreateLocationAsync(organizationId, actorId, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Ändert die Angaben eines Ortes.</summary>
    [HttpPatch("{id:guid}")]
    [Authorize(Policy = "LocationsWrite")]
    public async Task<ActionResult<LocationResponse>> Update(Guid id, LocationRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        Validate(request, requireName: false);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var updated = await events.UpdateLocationAsync(organizationId, actorId, id, request, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(nameof(request), exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Prüft Ortsnamen, Adresse und Kapazität.</summary>
    private void Validate(LocationRequest request, bool requireName)
    {
        if ((requireName && string.IsNullOrWhiteSpace(request.Name)) || request.Name?.Trim().Length > 200)
            ModelState.AddModelError(nameof(request.Name), "Name is required and cannot exceed 200 characters.");
        if (request.Address?.Trim().Length > 500)
            ModelState.AddModelError(nameof(request.Address), "Address cannot exceed 500 characters.");
        if (request.Capacity is <= 0)
            ModelState.AddModelError(nameof(request.Capacity), "Capacity must be positive.");
    }
}
