namespace WeVerein.Api.Services;

/// <summary>Kennzeichnet eine fehlende oder ungültige SMTP-Konfiguration.</summary>
public sealed class SmtpConfigurationException(string message) : Exception(message);
