namespace WeVerein.Api.Services;

/// <summary>Beschreibt einen fachlichen Konflikt bei der Administrations- und Rollenverwaltung.</summary>
public sealed class AdministrationConflictException(string message) : InvalidOperationException(message);
