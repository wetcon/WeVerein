namespace WeVerein.Api.Services;

/// <summary>Löscht abgelaufene Antragsbelege periodisch im Hintergrund nach Ablauf ihrer Aufbewahrungsfrist.</summary>
public sealed class MemberRequestRetentionBackgroundService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<MemberRequestRetentionBackgroundService> logger) : BackgroundService
{
    /// <summary>Startet die periodische Bereinigung mit dem konfigurierten Intervall.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = configuration.GetValue<int?>("MemberRequests:RetentionIntervalSeconds") ?? 3600;
        if (seconds < 1) seconds = 1;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                var retention = scope.ServiceProvider.GetRequiredService<MemberRequestRetentionService>();
                await retention.DeleteExpiredAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Die Bereinigung abgelaufener Antragsbelege ist fehlgeschlagen.");
            }
        }
    }
}
