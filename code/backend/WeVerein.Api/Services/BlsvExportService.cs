using System.Globalization;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Prüft und erstellt die BLSV-Bestandserhebung aller aktuellen Personenmitglieder.</summary>
public interface IBlsvExportService
{
    /// <summary>Ermittelt Umfang und Hinderungsgründe der Meldung, ohne eine Datei zu erzeugen.</summary>
    Task<BlsvExportPreviewResponse> PreviewAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Erzeugt die Excel-Datei und protokolliert den Export; bei unvollständigen Angaben wird er abgelehnt.</summary>
    Task<BlsvExportFile> ExportAsync(Guid organizationId, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>Enthält die fertige Excel-Datei der Bestandserhebung mit ihrem Dateinamen.</summary>
public sealed record BlsvExportFile(byte[] Content, string FileName);

/// <summary>Signalisiert, dass die Bestandserhebung wegen fehlender Angaben nicht erstellt werden darf.</summary>
public sealed class BlsvExportBlockedException(string message) : Exception(message);

/// <summary>Stellt die Meldezeilen aus Mitgliedern und ihren Abteilungen mit Spartenkennzeichen zusammen.</summary>
public sealed class BlsvExportService(WeVereinDbContext db) : IBlsvExportService
{
    private static readonly string[] Headers =
    [
        "Titel", "Name", "Vorname", "Namenszusatz", "Geschlecht", "Geburtsdatum", "Spartenkennzeichen"
    ];

    /// <inheritdoc />
    public async Task<BlsvExportPreviewResponse> PreviewAsync(Guid organizationId, CancellationToken cancellationToken) =>
        (await CollectAsync(organizationId, cancellationToken)).Preview;

    /// <inheritdoc />
    public async Task<BlsvExportFile> ExportAsync(
        Guid organizationId, Guid actorId, CancellationToken cancellationToken)
    {
        var (preview, rows, today) = await CollectAsync(organizationId, cancellationToken);
        if (preview.MemberCount == 0)
            throw new BlsvExportBlockedException("Es sind keine aktuellen Personenmitglieder für die Meldung vorhanden.");
        if (preview.Issues.Count > 0)
            throw new BlsvExportBlockedException(
                $"Bei {preview.Issues.Count} Mitgliedern fehlen Angaben für die Meldung. Es wurde keine Datei erstellt.");

        var content = XlsxWriter.Write("Bestandserhebung", Headers, rows);
        db.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "MemberBlsvExported",
            EntityType = "MemberExport",
            EntityId = Guid.NewGuid(),
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = $"BLSV-Bestandserhebung für {preview.MemberCount} Mitglieder mit {rows.Count} Zeilen erstellt."
        });
        await db.SaveChangesAsync(cancellationToken);
        return new BlsvExportFile(content, $"blsv-bestandserhebung-{today:yyyy-MM-dd}.xlsx");
    }

    /// <summary>Lädt den aktuellen Mitgliederbestand und bildet je Mitglied und Sparte eine Meldezeile.</summary>
    private async Task<(BlsvExportPreviewResponse Preview, List<string?[]> Rows, DateOnly Today)> CollectAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var zone = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone).SingleAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);

        var currentMembers = await db.Members.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && !item.IsDeleted &&
                           (item.EntryDate == null || item.EntryDate <= today) &&
                           (item.ExitDate == null ? item.Status != "Former" : item.ExitDate >= today))
            .ToListAsync(cancellationToken);
        var people = currentMembers.Where(item => item.MemberType == "Person")
            .OrderBy(item => item.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.MemberId)
            .ToArray();

        var groups = await db.Groups.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.IsActive && !item.IsDeleted &&
                           !item.IsMainGroup && item.IsClubAssociationRelevant)
            .ToListAsync(cancellationToken);
        var codes = groups.Where(item => !string.IsNullOrWhiteSpace(item.SportDivisionCode))
            .ToDictionary(item => item.GroupId, item => item.SportDivisionCode!);
        var assignments = (await db.GroupAssignments.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.MemberId != null)
                .ToListAsync(cancellationToken))
            .ToLookup(item => item.MemberId!.Value);

        var rows = new List<string?[]>();
        var issues = new List<BlsvExportIssueResponse>();
        foreach (var member in people)
        {
            var memberCodes = CurrentGroupIds(member, assignments[member.MemberId].ToArray(), today)
                .Where(codes.ContainsKey).Select(groupId => codes[groupId])
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var missing = MissingFields(member, memberCodes.Length > 0);
            if (missing.Length > 0)
                issues.Add(new BlsvExportIssueResponse(member.MemberId, member.MemberNumber,
                    string.Join(" ", new[] { member.FirstName, member.LastName }.Where(value => !string.IsNullOrWhiteSpace(value))),
                    missing));
            rows.AddRange(memberCodes.Select(code => new[]
            {
                null, member.LastName, member.FirstName, null, member.Gender,
                member.BirthDate?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), code
            }));
        }

        var preview = new BlsvExportPreviewResponse(
            people.Length,
            rows.Count,
            currentMembers.Count - people.Length,
            groups.Where(item => !codes.ContainsKey(item.GroupId)).Select(item => item.Name)
                .Order(StringComparer.CurrentCultureIgnoreCase).ToArray(),
            issues);
        return (preview, rows, today);
    }

    /// <summary>Ermittelt die heute gültigen Gruppen eines Mitglieds einschließlich älterer Zuordnungen ohne Zeitraum.</summary>
    private static IEnumerable<Guid> CurrentGroupIds(
        Member member, IReadOnlyCollection<GroupAssignment> assignments, DateOnly today)
    {
        var untimed = (JsonSerializer.Deserialize<Guid[]>(member.GroupIds) ?? [])
            .Except(assignments.Select(item => item.GroupId));
        return assignments
            .Where(item => (item.ValidFrom is null || item.ValidFrom <= today) &&
                           (item.ValidUntil is null || item.ValidUntil >= today))
            .Select(item => item.GroupId)
            .Union(untimed);
    }

    /// <summary>Benennt die für eine gültige Meldezeile fehlenden Pflichtangaben eines Mitglieds.</summary>
    private static string[] MissingFields(Member member, bool hasCode) =>
        new[]
        {
            (Missing: string.IsNullOrWhiteSpace(member.FirstName), Field: "firstName"),
            (Missing: string.IsNullOrWhiteSpace(member.LastName), Field: "lastName"),
            (Missing: member.BirthDate is null, Field: "birthDate"),
            (Missing: member.Gender is null, Field: "gender"),
            (Missing: !hasCode, Field: "sportDivisionCode")
        }.Where(item => item.Missing).Select(item => item.Field).ToArray();
}
