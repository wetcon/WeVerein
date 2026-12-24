using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet das editierbare Mitgliederfreifeld für historische DFBNet-Nummern.</summary>
internal static class DfbNetOldNumberField
{
    private const string Label = "Alte Mitgliedsnummer";

    /// <summary>Liest die Felddefinition oder legt sie bei einer bestätigten Übernahme an.</summary>
    public static async Task<CustomFieldDefinition?> GetAsync(WeVereinDbContext db, Guid organizationId, bool create, CancellationToken cancellationToken)
    {
        var fields = await db.CustomFieldDefinitions.Where(field => field.OrganizationId == organizationId &&
            field.EntityType == "Member" && !field.IsDeleted && field.Label.ToLower() == Label.ToLower()).ToListAsync(cancellationToken);
        if (fields.Count > 1 || fields.Any(field => field.FieldType != "Text"))
            throw new DfbNetImportConflictException("Das Freifeld Alte Mitgliedsnummer ist mehrfach vorhanden oder kein Textfeld. Bitte prüfen Sie die Felddefinition.");
        if (fields.Count == 1) return fields[0];
        if (!create) return null;
        var field = new CustomFieldDefinition
        {
            CustomFieldId = Guid.NewGuid(), OrganizationId = organizationId,
            EntityType = "Member", Label = Label, FieldType = "Text"
        };
        db.CustomFieldDefinitions.Add(field);
        return field;
    }

    /// <summary>Liest einen gespeicherten Freifeldwert anhand der Feld-ID.</summary>
    public static string? Read(Member member, Guid? fieldId)
    {
        if (fieldId is null) return null;
        var values = JsonSerializer.Deserialize<Dictionary<Guid, string?>>(member.CustomFieldValues)
            ?? throw new InvalidOperationException("Die individuellen Mitgliederfelder sind ungültig.");
        return values.TryGetValue(fieldId.Value, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
    }

    /// <summary>Ergänzt eine historische Nummer, ohne einen abweichenden Freifeldwert zu überschreiben.</summary>
    public static bool Write(Member member, Guid fieldId, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var values = JsonSerializer.Deserialize<Dictionary<Guid, string?>>(member.CustomFieldValues)
            ?? throw new InvalidOperationException("Die individuellen Mitgliederfelder sind ungültig.");
        if (values.TryGetValue(fieldId, out var existing) && !string.IsNullOrWhiteSpace(existing) &&
            !string.Equals(existing.Trim(), value.Trim(), StringComparison.Ordinal)) return false;
        values[fieldId] = value.Trim();
        member.CustomFieldValues = JsonSerializer.Serialize(values);
        return true;
    }
}
