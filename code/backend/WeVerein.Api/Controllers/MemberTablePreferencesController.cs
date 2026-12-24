using System.Security.Claims;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/members/table-preference")]
public sealed class MemberTablePreferencesController(WeVereinDbContext dbContext) : ControllerBase
{
    private static readonly HashSet<string> AllowedColumns = MembersController.AllowedColumns;

    [HttpGet]
    public async Task<ActionResult<MemberTablePreferenceResponse>> Get(CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId))
        {
            return Forbid();
        }

        var preference = await dbContext.MemberTablePreferences
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.OrganizationId == organizationId && item.AdministratorId == administratorId,
                cancellationToken);

        if (preference is null)
        {
            return Ok(new MemberTablePreferenceResponse(
                MembersController.DefaultVisibleColumns,
                "lastName",
                "asc",
                25,
                null));
        }

        return Ok(ToResponse(preference));
    }

    [HttpPut]
    public async Task<ActionResult<MemberTablePreferenceResponse>> Save(
        MemberTablePreferenceRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetScope(out var organizationId, out var administratorId))
        {
            return Forbid();
        }

        var columns = request.VisibleColumns.Distinct(StringComparer.Ordinal).ToArray();
        if (columns.Length == 0 || columns.Any(column => !AllowedColumns.Contains(column)))
        {
            ModelState.AddModelError(nameof(request.VisibleColumns), "Select at least one supported column.");
        }

        if (!AllowedColumns.Contains(request.SortField))
        {
            ModelState.AddModelError(nameof(request.SortField), "The selected sort field is not supported.");
        }

        if (request.SortDirection is not ("asc" or "desc"))
        {
            ModelState.AddModelError(nameof(request.SortDirection), "SortDirection must be 'asc' or 'desc'.");
        }

        if (request.PageSize is < 10 or > 100)
        {
            ModelState.AddModelError(nameof(request.PageSize), "PageSize must be between 10 and 100.");
        }

        if (request.FrozenColumn is not null && !columns.Contains(request.FrozenColumn, StringComparer.Ordinal))
        {
            ModelState.AddModelError(nameof(request.FrozenColumn), "FrozenColumn must be one of the visible columns.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var preference = await dbContext.MemberTablePreferences.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.AdministratorId == administratorId,
            cancellationToken);

        if (preference is null)
        {
            preference = new MemberTablePreference
            {
                OrganizationId = organizationId,
                AdministratorId = administratorId,
                VisibleColumns = "[]",
                SortField = "lastName",
                SortDirection = "asc",
                PageSize = 25
            };
            dbContext.MemberTablePreferences.Add(preference);
        }

        preference.VisibleColumns = JsonSerializer.Serialize(columns);
        preference.SortField = request.SortField;
        preference.SortDirection = request.SortDirection;
        preference.PageSize = request.PageSize;
        preference.FrozenColumn = request.FrozenColumn;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToResponse(preference));
    }

    private bool TryGetScope(out Guid organizationId, out Guid administratorId)
    {
        var hasOrganization = Guid.TryParse(User.FindFirstValue("organization_id"), out organizationId);
        var hasAdministrator = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out administratorId);
        return hasOrganization && hasAdministrator;
    }

    /// <summary>Liefert gespeicherte Einstellungen ohne inzwischen entfernte Spalten und passt Sortierung sowie Fixierung daran an.</summary>
    private static MemberTablePreferenceResponse ToResponse(MemberTablePreference preference)
    {
        var storedColumns = JsonSerializer.Deserialize<string[]>(preference.VisibleColumns) ?? [];
        var columns = storedColumns.Where(AllowedColumns.Contains).Distinct(StringComparer.Ordinal).ToArray();
        if (columns.Length == 0)
        {
            columns = MembersController.DefaultVisibleColumns;
        }

        var sortField = AllowedColumns.Contains(preference.SortField) && columns.Contains(preference.SortField, StringComparer.Ordinal)
            ? preference.SortField
            : columns.Contains("lastName", StringComparer.Ordinal)
                ? "lastName"
                : columns[0];
        var frozenColumn = preference.FrozenColumn is not null && columns.Contains(preference.FrozenColumn, StringComparer.Ordinal)
            ? preference.FrozenColumn
            : null;
        return new MemberTablePreferenceResponse(
            columns,
            sortField,
            preference.SortDirection,
            preference.PageSize,
            frozenColumn);
    }
}
