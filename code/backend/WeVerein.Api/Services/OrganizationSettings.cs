using System.Text.Json;
using WeVerein.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Liest und prüft die organisationsgebundenen Einstellungen aus dem JSON-Feld der Organisation.</summary>
internal static class OrganizationSettings
{
    /// <summary>Schlüssel der Einstellung, ob neben Personen auch Organisationen Mitglieder sein dürfen.</summary>
    public const string AllowOrganizationMembersKey = "allowOrganizationMembers";

    /// <summary>Prüft, ob Organisationen als Mitglieder zugelassen sind; ein fehlender oder falscher Wert gilt als deaktiviert.</summary>
    public static bool AllowsOrganizationMembers(string? settings)
    {
        if (string.IsNullOrWhiteSpace(settings)) return false;
        try
        {
            using var document = JsonDocument.Parse(settings);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty(AllowOrganizationMembersKey, out var value) &&
                   value.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Liefert die Einstellung, ob Organisationen als Mitglieder zugelassen sind, für die angegebene Organisation.</summary>
    public static async Task<bool> AllowsOrganizationMembersAsync(
        WeVereinDbContext db, Guid organizationId, CancellationToken cancellationToken)
    {
        var settings = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Settings)
            .SingleOrDefaultAsync(cancellationToken);
        return AllowsOrganizationMembers(settings);
    }
}
