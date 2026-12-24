using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using WeVerein.Api.Controllers;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die Bereitstellung der gepflegten Anwendungsversion.</summary>
public sealed class VersionTests
{
    /// <summary>Liefert die Versionsnummer aus der Assembly-Information.</summary>
    [Fact]
    public void VersionEndpointReturnsManuallyConfiguredAssemblyVersion()
    {
        var controller = new VersionController
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = controller.Get();
        var response = Assert.IsType<VersionResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        var expected = typeof(VersionController).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion!.Split('+')[0];

        Assert.Equal(expected, response.Version);
        Assert.Matches(@"^\d+\.\d+\.\d+$", response.Version);
    }
}
