using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Prüft DFBNet-Dateien und schlägt organisationsgebundene Zuordnungen vor.</summary>
public interface IDfbNetPreviewService
{
    /// <summary>Liest eine CSV ohne Änderungen an der Datenbank.</summary>
    Task<DfbNetPreviewResponse> PreviewAsync(Guid organizationId, Stream file, CancellationToken cancellationToken);
}
