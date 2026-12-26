using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Verwaltet Vorschau, Hintergrundläufe und Ergebnisse von Massen-Einladungen zum Mitgliederzugang.</summary>
public interface IMemberInvitationBatchService
{
    /// <summary>Ermittelt Empfänger und übersprungene Mitglieder einer Auswahl, ohne Daten zu verändern.</summary>
    Task<MemberInvitationPreviewResponse> PreviewAsync(Guid organizationId, MemberInvitationSelectionRequest request, CancellationToken cancellationToken);

    /// <summary>Legt nach ausdrücklicher Bestätigung einen neuen Einladungslauf für eine Auswahl an.</summary>
    Task<MemberInvitationBatchResponse> StartAsync(Guid organizationId, Guid actorId, MemberInvitationBatchCreateRequest request, CancellationToken cancellationToken);

    /// <summary>Listet die Einladungsläufe einer Organisation absteigend nach Erstellungszeitpunkt.</summary>
    Task<IReadOnlyList<MemberInvitationBatchResponse>> ListAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Liefert einen Einladungslauf samt Ergebnis je Empfänger aus der eigenen Organisation.</summary>
    Task<MemberInvitationBatchDetailResponse?> GetAsync(Guid organizationId, Guid batchId, CancellationToken cancellationToken);

    /// <summary>Startet nach Bestätigung einen neuen Lauf ausschließlich für fehlgeschlagene Empfänger eines Laufs.</summary>
    Task<MemberInvitationBatchResponse?> RetryFailedAsync(Guid organizationId, Guid actorId, Guid batchId,
        MemberInvitationBatchRetryRequest request, CancellationToken cancellationToken);

    /// <summary>Verarbeitet alle wartenden oder unterbrochenen Einladungsläufe im Hintergrund.</summary>
    Task ProcessPendingAsync(CancellationToken cancellationToken);
}
