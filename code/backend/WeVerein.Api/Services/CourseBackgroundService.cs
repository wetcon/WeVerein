namespace WeVerein.Api.Services;

/// <summary>Gibt periodisch abgelaufene Kursreservierungen frei, lässt Wartelisten nachrücken und löscht Kontaktdaten nach Kursende.</summary>
public sealed class CourseBackgroundService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<CourseBackgroundService> logger) : BackgroundService
{
    /// <summary>Startet die periodische Verarbeitung mit dem konfigurierten Intervall.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = configuration.GetValue<int?>("Courses:BackgroundIntervalSeconds") ?? 60;
        if (seconds < 1) seconds = 1;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<ICourseService>();
                var changed = await service.ProcessBackgroundAsync(DateTimeOffset.UtcNow, stoppingToken);
                if (changed > 0)
                    logger.LogInformation("Kurs-Hintergrunddienst hat {Count} Einträge verarbeitet.", changed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Der Kurs-Hintergrunddienst ist fehlgeschlagen.");
            }
        }
    }
}
