using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Stellt den vollständigen XML-Export ausgewählter Mitglieder samt verknüpfter Daten bereit.</summary>
public interface IMemberXmlExportService
{
    /// <summary>Erzeugt eine vollständige XML-Datei in einer temporären Datei, die nach dem Ausliefern gelöscht wird.</summary>
    Task<Stream> ExportAsync(
        Guid organizationId,
        Guid actorId,
        IReadOnlyList<Member> selectedMembers,
        CancellationToken cancellationToken);
}

/// <summary>Signalisiert einen technischen Fehler beim vollständigen Erstellen eines XML-Exports.</summary>
public sealed class MemberExportException(string message, Exception innerException)
    : Exception(message, innerException);
