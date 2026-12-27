namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt die Web-Push-Einstellungen mit lesbarem öffentlichem Schlüssel und ohne Rückgabe des privaten Schlüssels.</summary>
public sealed record WebPushSettingsResponse(
    string PublicKey,
    string Subject,
    bool HasPrivateKey,
    bool IsConfigured,
    bool UsesFallback,
    bool Simulation);

/// <summary>Enthält die zu speichernden VAPID-Werte samt optionalem neuem oder zu entfernendem privatem Schlüssel.</summary>
public sealed class WebPushSettingsUpdateRequest
{
    public string? PublicKey { get; init; }
    public string? Subject { get; init; }
    public string? PrivateKey { get; init; }
    public bool ClearPrivateKey { get; init; }
}
