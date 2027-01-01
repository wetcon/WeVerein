using System.Globalization;
using System.Security.Claims;
using System.Text;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using FileShare = System.IO.FileShare;

namespace WeVerein.Api.Controllers;

[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/members")]
public sealed class MembersController(WeVereinDbContext dbContext, IMemberXmlExportService xmlExportService) : ControllerBase
{
    internal static readonly string[] DefaultVisibleColumns =
    [
        "firstName", "lastName", "primaryEmail", "status"
    ];

    internal static readonly HashSet<string> AllowedColumns =
    [
        "firstName", "lastName", "primaryEmail", "entryDate", "exitDate", "status", "memberNumber"
    ];
    private static readonly HashSet<string> AllowedExportFields =
    [
        .. AllowedColumns, "companyName", "memberId", "memberType", "birthDate", "addressStreet", "addressCity", "addressPostalCode", "customFieldValues", "phone", "mobile"
    ];
    private static readonly string[] RequiredXmlExportPermissions =
    [
        "members.read", "contacts.read", "finance.read", "administration.read"
    ];

    [HttpGet]
    public async Task<ActionResult<MemberListResponse>> GetMembers(
        [FromQuery] MemberListQuery request,
        CancellationToken cancellationToken)
    {
        if (request.Page < 1 || request.PageSize is < 1 or > 100)
        {
            ModelState.AddModelError(nameof(request.Page), "Page must be positive and PageSize must be between 1 and 100.");
            return ValidationProblem(ModelState);
        }

        if (request.VisibleColumns is { Length: 0 } ||
            request.VisibleColumns?.Any(column => !AllowedColumns.Contains(column)) == true)
        {
            ModelState.AddModelError(nameof(request.VisibleColumns), "VisibleColumns must contain supported column names.");
            return ValidationProblem(ModelState);
        }

        if (request.SortField is not null &&
            (!AllowedColumns.Contains(request.SortField) ||
             request.VisibleColumns is not null && !request.VisibleColumns.Contains(request.SortField, StringComparer.Ordinal)))
        {
            ModelState.AddModelError(nameof(request.SortField), "SortField must name a visible, supported column.");
        }

        if (!string.IsNullOrEmpty(request.AccessStatus) && !MemberListFilter.AllowedAccessStatuses.Contains(request.AccessStatus))
        {
            ModelState.AddModelError(nameof(request.AccessStatus), "AccessStatus must name a supported access status.");
        }

        if (request.SortDirection is not null &&
            request.SortDirection is not ("asc" or "desc"))
        {
            ModelState.AddModelError(nameof(request.SortDirection), "SortDirection must be 'asc' or 'desc'.");
        }

        if (!AnniversaryFilter.IsValidSelection(request.AnniversaryYear, request.AnniversaryBasis))
        {
            ModelState.AddModelError(nameof(request.AnniversaryYear),
                "AnniversaryYear must be a valid year and AnniversaryBasis must be 'Birthday', 'Membership' or 'Both'.");
        }

        if (request.Page > int.MaxValue / request.PageSize)
        {
            ModelState.AddModelError(nameof(request.Page), "Page is too large for the selected PageSize.");
            return ValidationProblem(ModelState);
        }

        if (!Guid.TryParse(User.FindFirstValue("organization_id"), out var organizationId))
        {
            return Forbid();
        }

        if (request.GroupId is { } groupId &&
            !await MemberListFilter.IsValidGroupAsync(dbContext, organizationId, groupId, cancellationToken))
        {
            ModelState.AddModelError(nameof(request.GroupId), "GroupId must name an available group.");
        }
        if (request.HonorIds is { Length: > 0 } honorIds &&
            !await MemberListFilter.AreValidHonorsAsync(dbContext, organizationId, honorIds, cancellationToken))
        {
            ModelState.AddModelError(nameof(request.HonorIds), "HonorIds must name available honors.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var visibleColumns = (request.VisibleColumns ?? DefaultVisibleColumns).ToHashSet(StringComparer.Ordinal);
        var today = request.GroupId is null
            ? default
            : await OrganizationClock.GetLocalTodayAsync(dbContext, organizationId, cancellationToken);
        var members = FilterMembers(organizationId, request, visibleColumns, today);

        var sortField = AllowedColumns.Contains(request.SortField ?? "") &&
                        visibleColumns.Contains(request.SortField!)
            ? request.SortField!
            : visibleColumns.Contains("lastName")
                ? "lastName"
                : visibleColumns.OrderBy(column => column, StringComparer.Ordinal).FirstOrDefault() ?? "lastName";
        var descending = string.Equals(request.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        var ordered = OrderMembers(members, sortField, descending);
        var totalCount = await members.CountAsync(cancellationToken);
        var payerIds = (await dbContext.ContributionPayerAssignments.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.PayerMemberId != null)
            .Select(item => item.PayerMemberId!.Value).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var items = await ordered
            .ThenBy(member => member.MemberId)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(member => new MemberListItem(
                member.MemberId,
                member.MemberType,
                member.FirstName,
                member.LastName,
                member.CompanyName,
                member.PrimaryEmail,
                member.EntryDate,
                member.ExitDate,
                member.Status,
                member.MemberNumber,
                member.PaysForOthers,
                member.HasNoBankAccount))
            .ToListAsync(cancellationToken);
        items = items.Select(item => item.PaysForOthers || payerIds.Contains(item.MemberId)
            ? item with { PaysForOthers = true } : item).ToList();

        return Ok(new MemberListResponse(items, totalCount, request.Page, request.PageSize));
    }

    /// <summary>Übernimmt die gewählten Mitglieder als feste Empfängerauswahl für eine E-Mail-Kampagne.</summary>
    [HttpPost("email-recipient-selection")]
    [Authorize(Policy = "CommunicationsRead")]
    [Authorize(Policy = "CommunicationsWrite")]
    public async Task<ActionResult<Guid[]>> ResolveEmailRecipientSelection(
        MemberSelectionRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var filter = request.Filter;
        if (filter is null || !HasValidSelection(request.SelectAll, request.MemberIds, request.ExcludedMemberIds) ||
            filter.VisibleColumns is { Length: 0 } ||
            filter.VisibleColumns?.Any(field => !AllowedColumns.Contains(field)) == true ||
            (!string.IsNullOrEmpty(filter.AccessStatus) && !MemberListFilter.AllowedAccessStatuses.Contains(filter.AccessStatus)) ||
            !AnniversaryFilter.IsValidSelection(filter.AnniversaryYear, filter.AnniversaryBasis) ||
            (filter.GroupId is { } groupId &&
                !await MemberListFilter.IsValidGroupAsync(dbContext, organizationId, groupId, cancellationToken)) ||
            (filter.HonorIds is { Length: > 0 } honorIds &&
                !await MemberListFilter.AreValidHonorsAsync(dbContext, organizationId, honorIds, cancellationToken)))
        {
            ModelState.AddModelError(nameof(request), "Bitte wählen Sie gültige Mitglieder aus.");
            return ValidationProblem(ModelState);
        }

        var selection = await MemberListFilter.QuerySelectionAsync(dbContext, organizationId, filter,
            request.MemberIds, request.SelectAll, request.ExcludedMemberIds, cancellationToken);
        return Ok(await selection.Select(member => member.MemberId).ToArrayAsync(cancellationToken));
    }

    /// <summary>Exportiert ausgewählte Mitglieder innerhalb der aktuellen Filter und freigegebenen Mitgliederfelder.</summary>
    [HttpPost("export")]
    public async Task<IActionResult> Export(MemberExportRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.Filter is null || !HasValidSelection(request.SelectAll, request.MemberIds, request.ExcludedMemberIds) ||
            request.Fields is null || request.Fields.Count == 0 ||
            request.Fields.Any(field => !AllowedExportFields.Contains(field)) ||
            request.Fields.Distinct(StringComparer.Ordinal).Count() != request.Fields.Count ||
            request.Filter.VisibleColumns is { Length: 0 } ||
            request.Filter.VisibleColumns?.Any(field => !AllowedColumns.Contains(field)) == true ||
            (!string.IsNullOrEmpty(request.Filter.AccessStatus) &&
                !MemberListFilter.AllowedAccessStatuses.Contains(request.Filter.AccessStatus)) ||
            !AnniversaryFilter.IsValidSelection(request.Filter.AnniversaryYear, request.Filter.AnniversaryBasis))
        {
            ModelState.AddModelError(nameof(request), "Bitte wählen Sie gültige Mitglieder und freigegebene Felder aus.");
            return ValidationProblem(ModelState);
        }
        if (request.Filter.GroupId is { } groupId &&
            !await MemberListFilter.IsValidGroupAsync(dbContext, organizationId, groupId, cancellationToken))
        {
            ModelState.AddModelError(nameof(request.Filter), "Bitte wählen Sie eine gültige Gruppe aus.");
            return ValidationProblem(ModelState);
        }
        if (request.Filter.HonorIds is { Length: > 0 } honorIds &&
            !await MemberListFilter.AreValidHonorsAsync(dbContext, organizationId, honorIds, cancellationToken))
        {
            ModelState.AddModelError(nameof(request.Filter), "Bitte wählen Sie gültige Ehrungen aus.");
            return ValidationProblem(ModelState);
        }
        var visibleColumns = (request.Filter.VisibleColumns ?? DefaultVisibleColumns).ToHashSet(StringComparer.Ordinal);
        var members = await CollectExportMembersAsync(organizationId, request.Filter, visibleColumns, request.SelectAll,
            request.MemberIds, request.ExcludedMemberIds, cancellationToken);
        var path = Path.Combine(Path.GetTempPath(), $"weverein-export-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await using var writer = new StreamWriter(file, new UTF8Encoding(true), 64 * 1024, leaveOpen: true);
                await writer.WriteLineAsync(string.Join(";", request.Fields.Select(CsvExport.Escape)));
                foreach (var member in members)
                    await writer.WriteLineAsync(string.Join(";", request.Fields.Select(field => CsvExport.Escape(ExportValue(member, field)))));
                await writer.FlushAsync(cancellationToken);
                await file.FlushAsync(cancellationToken);
            }
            dbContext.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AdministratorId = actorId,
                Action = "MemberCsvExported",
                EntityType = "MemberExport",
                EntityId = Guid.NewGuid(),
                OccurredAt = DateTimeOffset.UtcNow,
                ChangeSummary = $"CSV-Export für {members.Count} Mitglieder erstellt."
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return File(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                    64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.DeleteOnClose),
                "text/csv; charset=utf-8", "mitglieder.csv");
        }
        catch (OperationCanceledException)
        {
            TryDeleteExportFile(path);
            throw;
        }
        catch (Exception)
        {
            TryDeleteExportFile(path);
            return Problem(
                title: "Export fehlgeschlagen",
                detail: "Der Export konnte nicht vollständig erstellt werden. Es wurde keine Datei bereitgestellt.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>Exportiert ausgewählte Mitglieder samt direkt zugeordneter Zahler als vollständiges XML.</summary>
    [HttpPost("export/xml")]
    public async Task<IActionResult> ExportXml(MemberXmlExportRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.Filter is null || !HasValidSelection(request.SelectAll, request.MemberIds, request.ExcludedMemberIds) ||
            request.Filter.VisibleColumns is { Length: 0 } ||
            request.Filter.VisibleColumns?.Any(field => !AllowedColumns.Contains(field)) == true ||
            (!string.IsNullOrEmpty(request.Filter.AccessStatus) &&
                !MemberListFilter.AllowedAccessStatuses.Contains(request.Filter.AccessStatus)) ||
            !AnniversaryFilter.IsValidSelection(request.Filter.AnniversaryYear, request.Filter.AnniversaryBasis))
        {
            ModelState.AddModelError(nameof(request), "Bitte wählen Sie gültige Mitglieder aus.");
            return ValidationProblem(ModelState);
        }
        if (request.Filter.GroupId is { } groupId &&
            !await MemberListFilter.IsValidGroupAsync(dbContext, organizationId, groupId, cancellationToken))
        {
            ModelState.AddModelError(nameof(request.Filter), "Bitte wählen Sie eine gültige Gruppe aus.");
            return ValidationProblem(ModelState);
        }
        if (request.Filter.HonorIds is { Length: > 0 } honorIds &&
            !await MemberListFilter.AreValidHonorsAsync(dbContext, organizationId, honorIds, cancellationToken))
        {
            ModelState.AddModelError(nameof(request.Filter), "Bitte wählen Sie gültige Ehrungen aus.");
            return ValidationProblem(ModelState);
        }
        if (!request.Confirmed)
        {
            ModelState.AddModelError(nameof(request.Confirmed), "Bitte bestätigen Sie den Hinweis auf sensible Daten.");
            return ValidationProblem(ModelState);
        }
        var permissions = await EffectivePermissions.GetAsync(dbContext, organizationId, actorId, cancellationToken);
        var missingPermissions = RequiredXmlExportPermissions.Where(permission => !permissions.Contains(permission)).ToArray();
        if (missingPermissions.Length > 0)
        {
            return Problem(
                title: "XML-Export nicht möglich",
                detail: $"Für den vollständigen XML-Export fehlen Leserechte: {string.Join(", ", missingPermissions.Select(DescribePermission))}.",
                statusCode: StatusCodes.Status403Forbidden);
        }
        var visibleColumns = (request.Filter.VisibleColumns ?? DefaultVisibleColumns).ToHashSet(StringComparer.Ordinal);
        var members = await CollectExportMembersAsync(organizationId, request.Filter, visibleColumns, request.SelectAll,
            request.MemberIds, request.ExcludedMemberIds, cancellationToken);
        try
        {
            var stream = await xmlExportService.ExportAsync(organizationId, actorId, members, cancellationToken);
            Response.Headers.CacheControl = "no-store";
            return File(stream, "application/xml; charset=utf-8", "mitglieder.xml");
        }
        catch (MemberExportException exception)
        {
            return Problem(
                title: "Export fehlgeschlagen",
                detail: exception.Message,
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>Prüft, ob eine Exportanfrage eine eindeutige Einzelauswahl oder eine gültige Alle-Auswahl mit Ausschlüssen enthält.</summary>
    private static bool HasValidSelection(
        bool selectAll,
        IReadOnlyList<Guid>? memberIds,
        IReadOnlyList<Guid>? excludedMemberIds) =>
        (selectAll || (memberIds is { Count: > 0 } && memberIds.Distinct().Count() == memberIds.Count)) &&
        (excludedMemberIds is null || excludedMemberIds.Distinct().Count() == excludedMemberIds.Count);

    /// <summary>Wählt die gefilterten Mitglieder für den Export über Einzelauswahl oder Alle-Auswahl mit Ausschlüssen aus.</summary>
    private async Task<List<Member>> CollectExportMembersAsync(
        Guid organizationId,
        MemberListQuery filter,
        HashSet<string> visibleColumns,
        bool selectAll,
        IReadOnlyList<Guid>? memberIds,
        IReadOnlyList<Guid>? excludedMemberIds,
        CancellationToken cancellationToken)
    {
        var today = filter.GroupId is null
            ? default
            : await OrganizationClock.GetLocalTodayAsync(dbContext, organizationId, cancellationToken);
        var members = MemberListFilter.Apply(dbContext, organizationId, filter, visibleColumns, today);
        if (selectAll)
        {
            if (excludedMemberIds is { Count: > 0 })
            {
                var excluded = excludedMemberIds.ToArray();
                members = members.Where(item => !excluded.Contains(item.MemberId));
            }
        }
        else
        {
            var ids = memberIds!.ToArray();
            members = members.Where(item => ids.Contains(item.MemberId));
        }
        return await members.OrderBy(item => item.MemberId).ToListAsync(cancellationToken);
    }

    /// <summary>Wendet dieselben Organisations-, Listen- und Suchfilter auf Anzeige und Export an.</summary>
    private IQueryable<Member> FilterMembers(Guid organizationId, MemberListQuery request, HashSet<string> visibleColumns, DateOnly today) =>
        MemberListFilter.Apply(dbContext, organizationId, request, visibleColumns, today);

    /// <summary>Liefert ausschließlich ein für den Mitgliederexport zugelassenes Profilfeld.</summary>
    private static string? ExportValue(Member member, string field) => field switch
    {
        "firstName" => member.FirstName,
        "lastName" => member.LastName,
        "companyName" => member.CompanyName,
        "primaryEmail" => member.PrimaryEmail,
        "status" => member.Status,
        "entryDate" => member.EntryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "exitDate" => member.ExitDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "memberId" => member.MemberId.ToString(),
        "memberNumber" => member.MemberNumber?.ToString(CultureInfo.InvariantCulture),
        "memberType" => member.MemberType,
        "birthDate" => member.BirthDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "addressStreet" => member.Address?.Street,
        "addressCity" => member.Address?.City,
        "addressPostalCode" => member.Address?.PostalCode,
        "customFieldValues" => member.CustomFieldValues,
        "phone" => member.Phone,
        "mobile" => member.Mobile,
        _ => throw new InvalidOperationException("Das Exportfeld ist nicht freigegeben.")
    };

    /// <summary>Benennt eine für den XML-Export fehlende Berechtigung verständlich für die Fehlermeldung.</summary>
    private static string DescribePermission(string permission) => permission switch
    {
        "members.read" => "Mitglieder (members.read)",
        "contacts.read" => "Kontakte (contacts.read)",
        "finance.read" => "Finanzen (finance.read)",
        "administration.read" => "Administration (administration.read)",
        _ => permission
    };

    /// <summary>Entfernt eine temporäre Exportdatei im Fehlerfall ohne eine Ausnahme zu überdecken.</summary>
    private static void TryDeleteExportFile(string path)
    {
        try
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static IOrderedQueryable<Member> OrderMembers(
        IQueryable<Member> members,
        string field,
        bool descending) =>
        (field, descending) switch
        {
            ("firstName", false) => members.OrderBy(member => member.FirstName),
            ("firstName", true) => members.OrderByDescending(member => member.FirstName),
            ("lastName", false) => members.OrderBy(member => member.LastName),
            ("lastName", true) => members.OrderByDescending(member => member.LastName),
            ("companyName", false) => members.OrderBy(member => member.CompanyName),
            ("companyName", true) => members.OrderByDescending(member => member.CompanyName),
            ("primaryEmail", false) => members.OrderBy(member => member.PrimaryEmail),
            ("primaryEmail", true) => members.OrderByDescending(member => member.PrimaryEmail),
            ("entryDate", false) => members.OrderBy(member => member.EntryDate),
            ("entryDate", true) => members.OrderByDescending(member => member.EntryDate),
            ("exitDate", false) => members.OrderBy(member => member.ExitDate),
            ("exitDate", true) => members.OrderByDescending(member => member.ExitDate),
            ("status", false) => members.OrderBy(member => member.Status),
            ("status", true) => members.OrderByDescending(member => member.Status),
            ("memberNumber", false) => members.OrderBy(member => member.MemberNumber),
            ("memberNumber", true) => members.OrderByDescending(member => member.MemberNumber),
            (_, false) => members.OrderBy(member => member.LastName),
            _ => members.OrderByDescending(member => member.LastName)
        };
}
