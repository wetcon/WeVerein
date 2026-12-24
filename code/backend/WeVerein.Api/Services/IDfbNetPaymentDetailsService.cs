using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Liefert organisationsgebundene Finanz- und Quellhistorie einer DFBNet-Übernahme.</summary>
public interface IDfbNetPaymentDetailsService
{
    /// <summary>Liest die geschützten Angaben eines verfügbaren Mitglieds und seines ausgewählten Zahlers.</summary>
    Task<DfbNetPaymentDetailsResponse?> GetAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken);

    /// <summary>Korrigiert nach einzelner Bestätigung ein Bank- oder Mandatsfeld ohne veraltete Daten zu überschreiben.</summary>
    Task<bool> CorrectAsync(Guid organizationId, Guid actorId, Guid memberId, string kind, Guid id,
        DfbNetPaymentCorrectionRequest request, CancellationToken cancellationToken);

    /// <summary>Liest das gespeicherte Mandatsformular eines verfügbaren Mandats.</summary>
    Task<DfbNetMandateDocumentContent?> GetMandateDocumentAsync(Guid organizationId, Guid memberId, Guid mandateId,
        CancellationToken cancellationToken);

    /// <summary>Speichert oder ersetzt das Mandatsformular nach Rechte- und Inhaltsprüfung.</summary>
    Task<bool> SaveMandateDocumentAsync(Guid organizationId, Guid actorId, Guid memberId, Guid mandateId,
        string fileName, string contentType, byte[] data, CancellationToken cancellationToken);
}
