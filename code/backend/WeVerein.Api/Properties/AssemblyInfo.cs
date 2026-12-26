using System.Reflection;

// Zentrale Versionsinformation: Haupt- und Nebenversion werden manuell gepflegt,
// die nächste Patchversion wird zusammen mit dem Changelog per Pull Request vorgeschlagen.
[assembly: AssemblyVersion(AppVersionInfo.Version + ".0")]
[assembly: AssemblyFileVersion(AppVersionInfo.Version + ".0")]
[assembly: AssemblyInformationalVersion(AppVersionInfo.Version)]

/// <summary>Enthält die Versionsnummer der Anwendung; die Patchversion wird automatisch fortgeschrieben.</summary>
internal static class AppVersionInfo
{
    public const string Version = "1.1.28";
}

