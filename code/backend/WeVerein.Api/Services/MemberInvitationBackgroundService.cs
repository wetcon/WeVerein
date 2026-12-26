namespace WeVerein.Api.Services;

/// <summary>Verarbeitet wartende Massen-Einladungsläufe periodisch im Hintergrund, auch nach einem Neustart.</summary>
public sealed class MemberInvitationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<MemberInvitationBackgroundService> logger) : BackgroundService
{
    /// <summary>Startet die periodische Verarbeitung mit dem konfigurierten Intervall.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = configuration.GetValue<int?>("MemberInvitations:BackgroundIntervalSeconds") ?? 3;
        if (seconds < 1) seconds = 1;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                var batches = scope.ServiceProvider.GetRequiredService<IMemberInvitationBatchService>();
                await batches.ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Die Verarbeitung der Massen-Einladungen ist fehlgeschlagen.");
            }
        }
    }
}
