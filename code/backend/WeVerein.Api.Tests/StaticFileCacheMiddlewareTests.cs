using Microsoft.AspNetCore.Http;
using WeVerein.Api.Security;

namespace WeVerein.Api.Tests;

/// <summary>Prüft die Cache-Header für Einstiegsdateien, gehashte Assets und API-Aufrufe.</summary>
public sealed class StaticFileCacheMiddlewareTests
{
    /// <summary>Führt die Middleware mit einem GET-Pfad aus und liefert die gesetzte Cache-Kopfzeile.</summary>
    private static async Task<string?> RunAsync(string path, string method = "GET")
    {
        var called = false;
        var middleware = new StaticFileCacheMiddleware(_ => { called = true; return Task.CompletedTask; });
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        await middleware.InvokeAsync(context);
        Assert.True(called);
        return context.Response.Headers["Cache-Control"];
    }

    /// <summary>Einstiegsdateien des Service Workers müssen vor jeder Verwendung revalidiert werden.</summary>
    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/sw.js")]
    [InlineData("/manifest.webmanifest")]
    [InlineData("/members/42")]
    public async Task EntryFilesRequireRevalidation(string path)
    {
        Assert.Equal("no-cache, must-revalidate", await RunAsync(path));
    }

    /// <summary>Gehashte Dateien unter assets dürfen langfristig unveränderlich gecacht werden.</summary>
    [Fact]
    public async Task HashedAssetsAreImmutable()
    {
        Assert.Equal("public, max-age=2592000, immutable", await RunAsync("/assets/index-abc123.js"));
    }

    /// <summary>API-Antworten erhalten durch diese Middleware keine Cache-Vorgabe.</summary>
    [Fact]
    public async Task ApiRequestsAreNotChanged()
    {
        Assert.Null(await RunAsync("/api/version"));
    }

    /// <summary>Andere Methoden als GET und HEAD bleiben unverändert.</summary>
    [Fact]
    public async Task NonReadRequestsAreNotChanged()
    {
        Assert.Null(await RunAsync("/index.html", "POST"));
    }
}
