using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt die gepflegte Versionsnummer der Anwendung öffentlich bereit.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/version")]
public sealed class VersionController : ControllerBase
{
    /// <summary>Liefert die Versionsnummer aus der Assembly-Information.</summary>
    [HttpGet]
    public ActionResult<VersionResponse> Get()
    {
        var assembly = typeof(VersionController).Assembly;
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = string.IsNullOrWhiteSpace(informationalVersion)
            ? assembly.GetName().Version?.ToString(3) ?? "0.0.0"
            : informationalVersion.Split('+')[0];
        Response.Headers.CacheControl = "no-store";
        return Ok(new VersionResponse(version));
    }
}

/// <summary>Enthält die aktuelle Anwendungsversion für die Oberfläche.</summary>
public sealed record VersionResponse(string Version);
