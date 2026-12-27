using System.Security.Claims;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet den organisationsgebundenen Katalog der Ehrungen einschließlich Beitragsbefreiung und Aktivstatus.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/honors")]
public sealed class HonorsController(WeVereinDbContext dbContext) : ControllerBase
{
    private static readonly string[] AllowedScopes = ["None", "Main", "All"];

    /// <summary>Liefert alle Ehrungen der eigenen Organisation in stabiler Namensreihenfolge.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<HonorResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out _)) return Forbid();
        var honors = await dbContext.Honors.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.Name).ThenBy(item => item.HonorId)
            .Select(item => new HonorResponse(
                item.HonorId, item.Name, item.Description, item.FeeExemptionScope, item.IsActive))
            .ToListAsync(cancellationToken);
        return Ok(honors);
    }

    /// <summary>Legt eine neue Ehrung nach Prüfung von Pflichtname, Länge, Eindeutigkeit und Geltungsbereich an.</summary>
    [HttpPost]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<HonorResponse>> Create(HonorRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId)) return Forbid();
        var name = NormalizeOptional(request.Name);
        ValidateName(name);
        var scope = ValidateScope(request.FeeExemptionScope, defaultScope: "None", out var scopeError);
        if (scopeError is not null) ModelState.AddModelError(nameof(request.FeeExemptionScope), scopeError);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        await using var transaction = await OrganizationWriteLock.BeginAsync(dbContext, organizationId, cancellationToken);
        await EnsureUniqueNameAsync(organizationId, name!, null, cancellationToken);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var honor = new Honor
        {
            HonorId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = name!,
            Description = NormalizeOptional(request.Description),
            FeeExemptionScope = scope,
            IsActive = request.IsActive ?? true
        };
        dbContext.Honors.Add(honor);
        AddAudit(organizationId, administratorId, honor.HonorId, "HonorCreated",
            $"Created honor {honor.Name}.");
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return CreatedAtAction(nameof(List), null, ToResponse(honor));
    }

    /// <summary>Ändert Name, Beschreibung, Beitragsbefreiung oder Aktivstatus einer vorhandenen Ehrung.</summary>
    [HttpPatch("{honorId:guid}")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<HonorResponse>> Update(
        Guid honorId, [FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId)) return Forbid();
        var honor = await dbContext.Honors.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.HonorId == honorId, cancellationToken);
        if (honor is null) return NotFound();
        if (body.ValueKind != JsonValueKind.Object)
        {
            ModelState.AddModelError(nameof(body), "Provide an honor object to update.");
            return ValidationProblem(ModelState);
        }

        var hasName = TryGetProperty(body, "name", out var nameElement);
        string? name = null;
        if (hasName)
        {
            if (nameElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
            {
                ModelState.AddModelError(nameof(Honor.Name), "Honor.Name must be a string.");
            }
            else
            {
                name = NormalizeOptional(nameElement.ValueKind == JsonValueKind.Null ? null : nameElement.GetString());
                if (name is null)
                    ModelState.AddModelError(nameof(Honor.Name), "Honor.Name is required.");
                else if (name.Length > 200)
                    ModelState.AddModelError(nameof(Honor.Name), "Honor.Name cannot exceed 200 characters.");
            }
        }
        var hasDescription = TryGetProperty(body, "description", out var descriptionElement);
        string? description = null;
        if (hasDescription)
        {
            if (descriptionElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                ModelState.AddModelError(nameof(Honor.Description), "Honor.Description must be a string.");
            else
                description = NormalizeOptional(descriptionElement.ValueKind == JsonValueKind.Null ? null : descriptionElement.GetString());
        }
        var hasScope = TryGetProperty(body, "feeExemptionScope", out var scopeElement);
        var scope = honor.FeeExemptionScope;
        if (hasScope)
        {
            if (scopeElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
            {
                ModelState.AddModelError(nameof(Honor.FeeExemptionScope), "FeeExemptionScope must be None, Main or All.");
            }
            else
            {
                scope = ValidateScope(scopeElement.ValueKind == JsonValueKind.Null ? null : scopeElement.GetString(),
                    defaultScope: "None", out var scopeError);
                if (scopeError is not null) ModelState.AddModelError(nameof(Honor.FeeExemptionScope), scopeError);
            }
        }
        var hasActive = TryGetProperty(body, "isActive", out var activeElement);
        if (!hasName && !(hasActive && !hasDescription && !hasScope))
            ModelState.AddModelError(nameof(Honor.Name), "Honor.Name is required.");
        var isActive = honor.IsActive;
        if (hasActive)
        {
            if (activeElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                ModelState.AddModelError(nameof(Honor.IsActive), "IsActive must be a boolean.");
            else
                isActive = activeElement.GetBoolean();
        }
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        await using var transaction = await OrganizationWriteLock.BeginAsync(dbContext, organizationId, cancellationToken);
        if (name is not null && !string.Equals(name, honor.Name, StringComparison.Ordinal))
            await EnsureUniqueNameAsync(organizationId, name, honorId, cancellationToken);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (name is not null) honor.Name = name;
        if (hasDescription) honor.Description = description;
        if (hasScope) honor.FeeExemptionScope = scope;
        if (hasActive) honor.IsActive = isActive;
        AddAudit(organizationId, administratorId, honor.HonorId, "HonorUpdated",
            $"Updated honor {honor.Name}; active {honor.IsActive}; fee exemption {honor.FeeExemptionScope}.");
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return Ok(ToResponse(honor));
    }

    /// <summary>Löscht eine nicht mehr verwendete Ehrung; bestehende Zuordnungen oder Beitragsforderungen verweigern dies.</summary>
    [HttpDelete("{honorId:guid}")]
    [Authorize(Policy = "MembersWrite")]
    public async Task<IActionResult> Delete(Guid honorId, CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId)) return Forbid();
        var honor = await dbContext.Honors.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.HonorId == honorId, cancellationToken);
        if (honor is null) return NotFound();
        var assigned = await dbContext.MemberHonors.AnyAsync(item =>
            item.OrganizationId == organizationId && item.HonorId == honorId, cancellationToken);
        var usedInClaim = await dbContext.ContributionClaims.AnyAsync(item =>
            item.OrganizationId == organizationId && item.FeeExemptionHonorId == honorId, cancellationToken);
        if (assigned || usedInClaim)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = assigned
                    ? "Die Ehrung ist Mitgliedern zugeordnet und kann nicht gelöscht werden. Bitte deaktivieren Sie sie."
                    : "Die Ehrung wird in Beitragsforderungen verwendet und kann nicht gelöscht werden. Bitte deaktivieren Sie sie."
            });
        }
        dbContext.Honors.Remove(honor);
        AddAudit(organizationId, administratorId, honor.HonorId, "HonorDeleted", $"Deleted honor {honor.Name}.");
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Prüft den Namen auf Pflichtwert und Höchstlänge.</summary>
    private void ValidateName(string? name)
    {
        if (name is null)
        {
            ModelState.AddModelError(nameof(Honor.Name), "Honor.Name is required.");
            return;
        }
        if (name.Length > 200)
            ModelState.AddModelError(nameof(Honor.Name), "Honor.Name cannot exceed 200 characters.");
    }

    /// <summary>Prüft die Eindeutigkeit des Namens ohne Beachtung der Groß- und Kleinschreibung je Organisation.</summary>
    private async Task EnsureUniqueNameAsync(
        Guid organizationId, string name, Guid? ignoreHonorId, CancellationToken cancellationToken)
    {
        var normalized = name.ToLowerInvariant();
        var query = dbContext.Honors.Where(item =>
            item.OrganizationId == organizationId && item.Name.ToLower() == normalized);
        if (ignoreHonorId is not null) query = query.Where(item => item.HonorId != ignoreHonorId.Value);
        if (await query.AnyAsync(cancellationToken))
            ModelState.AddModelError(nameof(Honor.Name), "Eine Ehrung mit diesem Namen existiert bereits.");
    }

    /// <summary>Liest den Geltungsbereich der Beitragsbefreiung und normalisiert leere Angaben auf den Standardwert.</summary>
    private static string ValidateScope(string? value, string defaultScope, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(value)) return defaultScope;
        var normalized = value.Trim();
        if (!AllowedScopes.Contains(normalized, StringComparer.Ordinal))
        {
            error = "FeeExemptionScope must be None, Main or All.";
            return defaultScope;
        }
        return normalized;
    }

    /// <summary>Sucht eine JSON-Eigenschaft unabhängig von der Schreibweise der Eigenschaftsnamen.</summary>
    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            value = property.Value;
            return true;
        }
        value = default;
        return false;
    }

    /// <summary>Normalisiert optionale Textangaben und behandelt leere Werte als nicht gesetzt.</summary>
    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Wandelt eine gespeicherte Ehrung in die API-Antwort um.</summary>
    private static HonorResponse ToResponse(Honor honor) =>
        new(honor.HonorId, honor.Name, honor.Description, honor.FeeExemptionScope, honor.IsActive);

    /// <summary>Liest Organisation und Konto aus den Ansprüchen der angemeldeten Sitzung.</summary>
    private bool TryGetScope(out Guid organizationId, out Guid administratorId) =>
        AdministratorScope.TryGet(User, out organizationId, out administratorId);

    /// <summary>Schreibt eine nachvollziehbare Katalogänderung mit Akteur und Zeitpunkt ins Änderungsprotokoll.</summary>
    private void AddAudit(Guid organizationId, Guid administratorId, Guid honorId, string action, string summary)
    {
        dbContext.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = administratorId,
            Action = action,
            EntityType = "Honor",
            EntityId = honorId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = summary.Length <= 500 ? summary : summary[..500]
        });
    }
}

/// <summary>Liest und ersetzt die Ehrungen eines organisationsgebundenen Mitglieds.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/members/{memberId:guid}/honors")]
public sealed class MemberHonorsController(WeVereinDbContext dbContext) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Liefert alle dem Mitglied zugeordneten Ehrungen einschließlich deaktivierter Katalogeinträge.</summary>
    [HttpGet]
    public async Task<IActionResult> List(Guid memberId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        if (!await dbContext.Members.AnyAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted, cancellationToken))
            return NotFound();
        return Ok(await LoadAssignmentsAsync(organizationId, memberId, cancellationToken));
    }

    /// <summary>Setzt die vollständige Zuordnungsliste eines Mitglieds nach Prüfung von Duplikaten und Aktivstatus.</summary>
    [HttpPut]
    [Authorize(Policy = "MembersWrite")]
    public async Task<IActionResult> Replace(Guid memberId, [FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var administratorId)) return Forbid();
        var memberExists = await dbContext.Members.AnyAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId && !item.IsDeleted, cancellationToken);
        if (!memberExists) return NotFound();
        var requested = ParseAssignments(body);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (requested.GroupBy(item => item.HonorId).Any(group => group.Count() > 1))
        {
            ModelState.AddModelError("honors", "Eine Ehrung darf höchstens einmal zugeordnet werden.");
            return ValidationProblem(ModelState);
        }
        if (requested.Any(item => (NormalizeComment(item.Comment)?.Length ?? 0) > 2000))
        {
            ModelState.AddModelError("honors", "Der Kommentar darf höchstens 2000 Zeichen lang sein.");
            return ValidationProblem(ModelState);
        }

        var requestedIds = requested.Select(item => item.HonorId).Distinct().ToArray();
        var honors = await dbContext.Honors.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && requestedIds.Contains(item.HonorId))
            .ToDictionaryAsync(item => item.HonorId, cancellationToken);
        var existing = await dbContext.MemberHonors
            .Where(item => item.OrganizationId == organizationId && item.MemberId == memberId)
            .ToListAsync(cancellationToken);
        var existingByHonor = existing.ToDictionary(item => item.HonorId);
        foreach (var request in requested)
        {
            if (!honors.TryGetValue(request.HonorId, out var honor))
            {
                ModelState.AddModelError("honors", "Die ausgewählte Ehrung ist für den Verein nicht verfügbar.");
                continue;
            }
            if (!honor.IsActive && !existingByHonor.ContainsKey(request.HonorId))
                ModelState.AddModelError("honors", $"Die Ehrung „{honor.Name}“ ist deaktiviert und kann nicht neu zugeordnet werden.");
        }
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        await using var transaction = await OrganizationWriteLock.BeginAsync(dbContext, organizationId, cancellationToken);
        var added = new List<string>();
        var changed = new List<string>();
        var removed = new List<string>();
        var existingIds = existing.Select(item => item.HonorId).ToArray();
        var existingNames = existingIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await dbContext.Honors.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && existingIds.Contains(item.HonorId))
                .ToDictionaryAsync(item => item.HonorId, item => item.Name, cancellationToken);
        foreach (var assignment in existing)
        {
            if (requestedIds.Contains(assignment.HonorId)) continue;
            dbContext.MemberHonors.Remove(assignment);
            removed.Add(existingNames.GetValueOrDefault(assignment.HonorId, assignment.HonorId.ToString()));
        }
        foreach (var request in requested)
        {
            if (existingByHonor.TryGetValue(request.HonorId, out var assignment))
            {
                var comment = NormalizeComment(request.Comment);
                if (assignment.AwardedAt != request.AwardedAt || assignment.Comment != comment)
                {
                    assignment.AwardedAt = request.AwardedAt;
                    assignment.Comment = comment;
                    changed.Add(honors[request.HonorId].Name);
                }
                continue;
            }
            dbContext.MemberHonors.Add(new MemberHonor
            {
                MemberHonorId = Guid.NewGuid(),
                OrganizationId = organizationId,
                MemberId = memberId,
                HonorId = request.HonorId,
                AwardedAt = request.AwardedAt,
                Comment = NormalizeComment(request.Comment)
            });
            added.Add(honors[request.HonorId].Name);
        }
        if (added.Count + changed.Count + removed.Count > 0)
        {
            var summary = string.Join("; ", new[]
            {
                added.Count > 0 ? $"Hinzugefügt: {string.Join(", ", added)}" : null,
                changed.Count > 0 ? $"Geändert: {string.Join(", ", changed)}" : null,
                removed.Count > 0 ? $"Entfernt: {string.Join(", ", removed)}" : null
            }.Where(part => part is not null));
            dbContext.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AdministratorId = administratorId,
                Action = "MemberHonorsChanged",
                EntityType = "Member",
                EntityId = memberId,
                OccurredAt = DateTimeOffset.UtcNow,
                ChangeSummary = summary.Length <= 500 ? summary : summary[..500]
            });
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return Ok(await LoadAssignmentsAsync(organizationId, memberId, cancellationToken));
    }

    /// <summary>Parst die Zuordnungsliste sowohl als JSON-Array als auch als Objekt mit dem Feld honors.</summary>
    private List<MemberHonorAssignmentRequest> ParseAssignments(JsonElement body)
    {
        var element = body;
        if (body.ValueKind == JsonValueKind.Object)
        {
            JsonElement? nested = null;
            foreach (var property in body.EnumerateObject())
            {
                if (!string.Equals(property.Name, "honors", StringComparison.OrdinalIgnoreCase)) continue;
                nested = property.Value;
                break;
            }
            if (nested is null)
            {
                ModelState.AddModelError("honors", "Provide a complete list of honors.");
                return [];
            }
            element = nested.Value;
        }
        if (element.ValueKind != JsonValueKind.Array)
        {
            ModelState.AddModelError("honors", "Provide a complete list of honors.");
            return [];
        }
        try
        {
            var parsed = JsonSerializer.Deserialize<List<MemberHonorAssignmentRequest>>(element.GetRawText(), JsonOptions);
            return parsed?.Where(item => item is not null).ToList() ?? [];
        }
        catch (JsonException)
        {
            ModelState.AddModelError("honors", "Die Zuordnungsliste enthält ungültige Werte.");
            return [];
        }
    }

    /// <summary>Lädt die zugeordneten Ehrungen eines Mitglieds samt Katalogwerten in stabiler Reihenfolge.</summary>
    private async Task<IReadOnlyList<MemberHonorResponse>> LoadAssignmentsAsync(
        Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var rows = await (from assignment in dbContext.MemberHonors.AsNoTracking()
            join honor in dbContext.Honors.AsNoTracking()
                on new { assignment.OrganizationId, assignment.HonorId } equals new { honor.OrganizationId, honor.HonorId }
            where assignment.OrganizationId == organizationId && assignment.MemberId == memberId
            select new MemberHonorResponse(
                honor.HonorId, honor.Name, honor.Description, honor.FeeExemptionScope, honor.IsActive, assignment.AwardedAt, assignment.Comment))
            .ToListAsync(cancellationToken);
        return rows.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.HonorId).ToArray();
    }

    /// <summary>Normalisiert den optionalen internen Kommentar und behandelt leere Angaben als nicht gesetzt.</summary>
    private static string? NormalizeComment(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
