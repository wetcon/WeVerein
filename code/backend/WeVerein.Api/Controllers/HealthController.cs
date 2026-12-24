using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt öffentliche Betriebsprüfungen für Liveness, Version und Datenbankbereitschaft bereit.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/health")]
public sealed class HealthController(WeVereinDbContext db, IWebHostEnvironment environment) : ControllerBase
{
    /// <summary>Meldet die Erreichbarkeit des Prozesses ohne Datenbankzugriff.</summary>
    [HttpGet]
    public ActionResult<HealthResponse> Liveness()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new HealthResponse("ok", ApplicationVersion(), DateTimeOffset.UtcNow, environment.EnvironmentName));
    }

    /// <summary>Prüft die Datenbankverbindung und meldet bei einem Fehler den Status 503.</summary>
    [HttpGet("ready")]
    public async Task<ActionResult<HealthResponse>> Readiness(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var databaseOk = false;
        try
        {
            databaseOk = await db.Database.CanConnectAsync(cancellationToken);
            if (databaseOk && db.Database.IsRelational())
                await db.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            databaseOk = false;
        }
        var response = new HealthResponse(databaseOk ? "ready" : "unavailable", ApplicationVersion(),
            DateTimeOffset.UtcNow, environment.EnvironmentName, databaseOk);
        return databaseOk ? Ok(response) : StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }

    /// <summary>Liest die Anwendungsversion defensiv aus der Assembly-Information.</summary>
    private static string ApplicationVersion()
    {
        var assembly = typeof(HealthController).Assembly;
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return string.IsNullOrWhiteSpace(informationalVersion)
            ? assembly.GetName().Version?.ToString(3) ?? "0.0.0"
            : informationalVersion.Split('+')[0];
    }
}

/// <summary>Beschreibt den Betriebszustand der Anwendung ohne interne Details preiszugeben.</summary>
public sealed record HealthResponse(
    string Status,
    string Version,
    DateTimeOffset CheckedAt,
    string Environment,
    bool? Database = null);
