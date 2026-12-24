using System.Reflection;

// Zentrale Versionsinformation: Haupt- und Nebenversion werden manuell gepflegt,
// die Patchversion wird bei jedem Push auf main automatisch erhöht.
[assembly: AssemblyVersion(AppVersionInfo.Version + ".0")]
[assembly: AssemblyFileVersion(AppVersionInfo.Version + ".0")]
[assembly: AssemblyInformationalVersion(AppVersionInfo.Version)]

/// <summary>Enthält die Versionsnummer der Anwendung; die Patchversion wird automatisch fortgeschrieben.</summary>
internal static class AppVersionInfo
{
    public const string Version = "1.0.22";
}

