namespace WeVerein.Api.Security;

/// <summary>Ergänzt baseline-Sicherheitsheader für alle Antworten und HSTS bei HTTPS im Produktionsbetrieb.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment environment)
{
    /// <summary>Schreibt die Kopfzeilen vor der Weitergabe der Antwort und führt anschließend die Pipeline aus.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
        context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        if (!environment.IsDevelopment() && context.Request.IsHttps)
            context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        await next(context);
    }
}
