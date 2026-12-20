using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Ingestion;
using SensorClimaCMC.Application.Options;

namespace SensorClimaCMC.Worker.Services;

/// <summary>Loop do Outbox: publica eventos pendentes na exchange <c>sensorclima.events</c>.</summary>
internal sealed class OutboxPublishingService(
    IServiceScopeFactory scopeFactory,
    OutboxSignal outboxSignal,
    IOptions<MessagingOptions> options,
    ILogger<OutboxPublishingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        var idle = TimeSpan.FromMilliseconds(o.OutboxPollIntervalMs);
        var failures = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int published;
                await using (var scope = scopeFactory.CreateAsyncScope())
                {
                    published = await scope.ServiceProvider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(stoppingToken);
                }
                failures = 0;
                if (published >= o.OutboxBatchSize) continue;
                await outboxSignal.WaitAsync(idle, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                failures++;
                var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(failures, 5))));
                logger.LogError(ex, "Erro no Outbox; aguardando {Delay}", delay);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }
}
