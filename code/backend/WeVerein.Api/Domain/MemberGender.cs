namespace WeVerein.Api.Domain;

/// <summary>Vereinheitlicht Geschlechtsangaben auf die gespeicherten Werte m, w und d.</summary>
public static class MemberGender
{
    /// <summary>Überführt eine importierte Bezeichnung in den gespeicherten Wert; unbekannte Angaben ergeben null.</summary>
    public static string? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "m" or "männlich" => "m",
        "w" or "weiblich" => "w",
        "d" or "divers" => "d",
        _ => null
    };
}
