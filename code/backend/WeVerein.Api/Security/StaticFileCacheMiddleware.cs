namespace WeVerein.Api.Security;

/// <summary>Setzt Cache-Header für statische Dateien und den SPA-Rückfall, damit Updates zuverlässig geladen werden.</summary>
public sealed class StaticFileCacheMiddleware(RequestDelegate next)
{
    private const string NoCache = "no-cache, must-revalidate";
    private const string ImmutableAssets = "public, max-age=2592000, immutable";

    /// <summary>Ordnet die Cache-Richtlinie anhand des Pfads zu und führt anschließend die Pipeline aus.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "";
        if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
            !path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers["Cache-Control"] = path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase)
                ? ImmutableAssets
                : NoCache;
        }
        await next(context);
    }
}
