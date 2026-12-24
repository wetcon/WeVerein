using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Stellt die erzeugte SEPA-XML-Datei ausschließlich für autorisierte Downloads bereit.</summary>
public sealed record PaymentFileContent(string FileName, string ContentType, byte[] Data);

/// <summary>Verwaltet prüfbare Beitragsläufe, Vorabinformationen und SEPA-Lastschriftdateien.</summary>
public interface IContributionRunService
{
    /// <summary>Liefert die auswählbaren Gruppen einschließlich Hauptverein für Beitragsläufe.</summary>
    Task<IReadOnlyList<ContributionRunGroupResponse>> ListGroupsAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Liefert die Beitragsläufe einer Organisation, optional auf ein Kalenderjahr begrenzt.</summary>
    Task<IReadOnlyList<ContributionRunSummaryResponse>> ListAsync(Guid organizationId, int? year, CancellationToken cancellationToken);

    /// <summary>Liefert einen Beitragslauf mit Vorschau, Status, Hinweisen und erzeugter Datei.</summary>
    Task<ContributionRunResponse?> GetAsync(Guid organizationId, Guid runId, CancellationToken cancellationToken);

    /// <summary>Legt einen Beitragslauf für ein Kalenderjahr an und erzeugt fehlende Jahresforderungen.</summary>
    Task<ContributionRunResponse> CreateAsync(Guid organizationId, Guid actorId, CreateContributionRunRequest request, CancellationToken cancellationToken);

    /// <summary>Ändert Zusammenfassung, Einzugsdatum oder Vorabfrist eines noch nicht exportierten Laufs.</summary>
    Task<ContributionRunResponse?> UpdateAsync(Guid organizationId, Guid actorId, Guid runId, UpdateContributionRunRequest request, CancellationToken cancellationToken);

    /// <summary>Löscht einen Beitragslauf ausschließlich im Status Vorbereitet samt Vorabinformationsprotokoll.</summary>
    Task<bool> DeleteAsync(Guid organizationId, Guid actorId, Guid runId, CancellationToken cancellationToken);

    /// <summary>Versendet die Vorabinformation je zahlendem Mitglied und protokolliert Erfolg oder Fehler.</summary>
    Task<ContributionRunResponse?> SendPreNotificationsAsync(Guid organizationId, Guid actorId, Guid runId, CancellationToken cancellationToken);

    /// <summary>Erzeugt nach Bestätigung und Fristprüfung die SEPA-XML-Lastschriftdatei.</summary>
    Task<ContributionRunResponse?> ExportAsync(Guid organizationId, Guid actorId, Guid runId, ExportContributionRunRequest request, CancellationToken cancellationToken);

    /// <summary>Bestätigt den manuellen Zahlungseingang eines exportierten Laufs.</summary>
    Task<ContributionRunResponse?> ConfirmCollectionAsync(Guid organizationId, Guid actorId, Guid runId, ConfirmContributionRunCollectionRequest request, CancellationToken cancellationToken);

    /// <summary>Erfasst eine Rückgabe und öffnet die betroffene Forderung mit Freigabepflicht.</summary>
    Task<ContributionRunResponse?> ReturnClaimAsync(Guid organizationId, Guid actorId, Guid runId, Guid claimId, ReturnContributionClaimRequest request, CancellationToken cancellationToken);

    /// <summary>Gibt einen fehlgeschlagenen Einzug nach Prüfung ausdrücklich für einen neuen Lauf frei.</summary>
    Task<bool> ApproveRetryAsync(Guid organizationId, Guid actorId, Guid claimId, CancellationToken cancellationToken);

    /// <summary>Liefert die gespeicherte XML-Datei eines erzeugten Zahlungsauftrags.</summary>
    Task<PaymentFileContent?> GetPaymentFileAsync(Guid organizationId, Guid paymentFileId, CancellationToken cancellationToken);
}
