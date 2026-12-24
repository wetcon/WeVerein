namespace WeVerein.Api.Services;

/// <summary>Signalisiert eine veraltete oder widersprüchliche bestätigte DFBNet-Übernahme.</summary>
public sealed class DfbNetImportConflictException(string message) : Exception(message);
