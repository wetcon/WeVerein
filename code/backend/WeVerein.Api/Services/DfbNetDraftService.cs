using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Bewahrt Entwürfe und erlaubt versionierte, organisationsgebundene Nachbearbeitung.</summary>
public sealed class DfbNetDraftService(WeVereinDbContext db) : IDfbNetDraftService
{
    private const int MaxSourceBytes = 5 * 1024 * 1024;

    /// <summary>Liefert Namen und offene Punkte ohne die übrigen vertraulichen Quellfelder.</summary>
    public async Task<IReadOnlyList<DfbNetDraftSummary>> ListAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var drafts = await db.DfbNetImportDrafts.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.ExternalNumber).ToListAsync(cancellationToken);
        return drafts.Select(item =>
        {
            var fields = ReadFields(item);
            fields.TryGetValue("Vorname", out var first);
            fields.TryGetValue("Nachname", out var last);
            return new DfbNetDraftSummary(item.DfbNetImportDraftId, item.ExternalNumber, first, last, ReadIssues(item));
        }).ToList();
    }

    /// <summary>Liefert alle gespeicherten Felder eines eigenen Vereinsentwurfs.</summary>
    public async Task<DfbNetDraftResponse?> GetAsync(Guid organizationId, Guid draftId, CancellationToken cancellationToken)
    {
        var draft = await db.DfbNetImportDrafts.AsNoTracking().SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.DfbNetImportDraftId == draftId, cancellationToken);
        return draft is null ? null : ToResponse(draft);
    }

    /// <summary>Aktualisiert Quellfelder und ergänzt fehlende Pflichtspalten, ohne die Mitgliedsnummer zu ändern.</summary>
    public async Task<DfbNetDraftResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid draftId, UpdateDfbNetDraftRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Version) || request.Fields is null || request.Fields.Any(item => item.Value is null))
            throw new ArgumentException("Version und vollständige Quellfelder sind erforderlich.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var draft = await db.DfbNetImportDrafts.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.DfbNetImportDraftId == draftId, cancellationToken);
        if (draft is null) return null;
        EnsureVersion(draft, request.Version);
        var original = ReadFields(draft);
        var numberColumn = original.Keys.SingleOrDefault(key => string.Equals(key, "Mitglieds-Nr", StringComparison.OrdinalIgnoreCase));
        var allowedAdditional = new[] { "Vorname", "Nachname", "Geburtsdatum", "Straße", "Ort", "PLZ" };
        if (request.Fields.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Fields.Count ||
            original.Keys.Any(key => !request.Fields.ContainsKey(key)) ||
            request.Fields.Keys.Any(key => !original.ContainsKey(key) && !allowedAdditional.Contains(key, StringComparer.OrdinalIgnoreCase)) ||
            (numberColumn is not null && request.Fields[numberColumn] != original[numberColumn]))
            throw new ArgumentException("Quellspalten dürfen nicht entfernt und die Mitgliedsnummer darf nicht verändert werden.");
        var source = JsonSerializer.Serialize(request.Fields);
        if (Encoding.UTF8.GetByteCount(source) > MaxSourceBytes)
            throw new ArgumentException("Die gespeicherten Quellfelder dürfen höchstens 5 MiB umfassen.");
        draft.SourceData = source;
        draft.Issues = JsonSerializer.Serialize(new[] { "Der bearbeitete Entwurf muss erneut geprüft und bestätigt werden." });
        Audit(organizationId, actorId, draftId, "DfbNetDraftUpdated", "DFBNet-Importentwurf bearbeitet.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToResponse(draft);
    }

    /// <summary>Entfernt nur den bestätigten Entwurf des eigenen Vereins.</summary>
    public async Task<bool> DeleteAsync(Guid organizationId, Guid actorId, Guid draftId, string version, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(version)) throw new ArgumentException("Die Entwurfsversion ist erforderlich.");
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var draft = await db.DfbNetImportDrafts.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId && item.DfbNetImportDraftId == draftId, cancellationToken);
        if (draft is null) return false;
        EnsureVersion(draft, version);
        db.DfbNetImportDrafts.Remove(draft);
        Audit(organizationId, actorId, draftId, "DfbNetDraftDeleted", "DFBNet-Importentwurf gelöscht.");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Prüft, ob der Entwurf seit seiner Anzeige verändert wurde.</summary>
    internal static void EnsureVersion(DfbNetImportDraft draft, string version)
    {
        if (!string.Equals(Version(draft), version, StringComparison.Ordinal))
            throw new DfbNetImportConflictException("Der Entwurf wurde inzwischen geändert. Bitte laden Sie ihn erneut.");
    }

    /// <summary>Berechnet eine Version aus Quelldaten und offenen Punkten.</summary>
    private static string Version(DfbNetImportDraft draft) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { draft.SourceData, draft.Issues }))));

    /// <summary>Liest die gespeicherten Quellfelder und erkennt ungültige Daten explizit.</summary>
    private static Dictionary<string, string> ReadFields(DfbNetImportDraft draft)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(draft.SourceData)
            ?? throw new InvalidOperationException("Die gespeicherten Entwurfsdaten sind ungültig.");
        return new Dictionary<string, string>(fields, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Liest die gespeicherten Nachbearbeitungshinweise.</summary>
    private static IReadOnlyList<string> ReadIssues(DfbNetImportDraft draft) =>
        JsonSerializer.Deserialize<string[]>(draft.Issues)
        ?? throw new InvalidOperationException("Die gespeicherten Entwurfshinweise sind ungültig.");

    /// <summary>Wandelt einen Entwurf samt Prüfsumme in die geschützte API-Antwort um.</summary>
    private static DfbNetDraftResponse ToResponse(DfbNetImportDraft draft) =>
        new(draft.DfbNetImportDraftId, draft.ExternalNumber, ReadFields(draft), ReadIssues(draft), Version(draft));

    /// <summary>Protokolliert die Aktion ohne vertrauliche Quellwerte.</summary>
    private void Audit(Guid organizationId, Guid actorId, Guid draftId, string action, string summary) =>
        db.AuditEntries.Add(new AuditEntry { AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId,
            AdministratorId = actorId, EntityType = "DfbNetDraft", EntityId = draftId, Action = action,
            ChangeSummary = summary, OccurredAt = DateTimeOffset.UtcNow });
}
