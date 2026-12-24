using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet organisationsgebundene DFBNet-Importentwürfe zur Nachbearbeitung.</summary>
public interface IDfbNetDraftService
{
    /// <summary>Liefert eine Übersicht der gespeicherten Entwürfe.</summary>
    Task<IReadOnlyList<DfbNetDraftSummary>> ListAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Liefert die Quelldaten und Version eines Entwurfs.</summary>
    Task<DfbNetDraftResponse?> GetAsync(Guid organizationId, Guid draftId, CancellationToken cancellationToken);

    /// <summary>Speichert überprüfte Quellfeldänderungen gegen eine unveränderte Entwurfsversion.</summary>
    Task<DfbNetDraftResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid draftId, UpdateDfbNetDraftRequest request, CancellationToken cancellationToken);

    /// <summary>Löscht eine ausdrücklich bestätigte, unveränderte Entwurfsversion.</summary>
    Task<bool> DeleteAsync(Guid organizationId, Guid actorId, Guid draftId, string version, CancellationToken cancellationToken);
}
