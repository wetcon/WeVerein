using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Erstellt überprüfbare Vorschauen und übernimmt bestätigte DFBNet-Mitglieder und Beiträge.</summary>
public interface IDfbNetImportService
{
    /// <summary>Erstellt eine Vorschau mit einer an Datei, Verein und ausführendes Konto gebundenen Version.</summary>
    Task<DfbNetPreviewResponse> PreviewAsync(Guid organizationId, Guid actorId, byte[] file, CancellationToken cancellationToken);

    /// <summary>Übernimmt bestätigte Entscheidungen, sofern der Datenstand der Vorschau noch aktuell ist.</summary>
    Task<DfbNetImportResponse> ImportAsync(Guid organizationId, Guid actorId, byte[] file, DfbNetImportRequest request, CancellationToken cancellationToken);
}
