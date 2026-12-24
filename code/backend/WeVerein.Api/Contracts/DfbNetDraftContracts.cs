namespace WeVerein.Api.Contracts;

/// <summary>Zeigt einen gespeicherten DFBNet-Entwurf in der Übersicht.</summary>
public sealed record DfbNetDraftSummary(Guid Id, string ExternalNumber, string? FirstName, string? LastName, IReadOnlyList<string> Issues);

/// <summary>Stellt die vollständigen Quellfelder und die Version eines Entwurfs zur geschützten Bearbeitung bereit.</summary>
public sealed record DfbNetDraftResponse(Guid Id, string ExternalNumber, IReadOnlyDictionary<string, string> Fields, IReadOnlyList<string> Issues, string Version);

/// <summary>Enthält einen vollständigen überarbeiteten Entwurf und dessen bisherige Version.</summary>
public sealed record UpdateDfbNetDraftRequest(string Version, IReadOnlyDictionary<string, string> Fields);

/// <summary>Bestätigt die Löschung der geprüften Version eines Entwurfs.</summary>
public sealed record DeleteDfbNetDraftRequest(string Version);
