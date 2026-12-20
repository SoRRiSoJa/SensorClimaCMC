using SensorClimaCMC.Application.Ingestion;

namespace SensorClimaCMC.Worker.Services;

/// <summary>Aplica a retenção de Inbox/Outbox processadas a cada hora.</summary>
internal sealed class MessagingCleanupService(IServiceScopeFactory scopeFactory, ILogger<MessagingCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IMessagingMaintenance>().PurgeAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha na limpeza de Inbox/Outbox");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
