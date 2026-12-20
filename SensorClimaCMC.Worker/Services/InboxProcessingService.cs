using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Ingestion;
using SensorClimaCMC.Application.Options;

namespace SensorClimaCMC.Worker.Services;

/// <summary>Loop que processa a Inbox (um escopo DI por lote; uma transação por mensagem).</summary>
internal sealed class InboxProcessingService(
    IServiceScopeFactory scopeFactory,
    InboxSignal inboxSignal,
    OutboxSignal outboxSignal,
    IOptions<MessagingOptions> options,
    ILogger<InboxProcessingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        var idle = TimeSpan.FromMilliseconds(o.InboxPollIntervalMs);
        var failures = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = 0;
                await using (var scope = scopeFactory.CreateAsyncScope())
                {
                    var processor = scope.ServiceProvider.GetRequiredService<IInboxProcessor>();
                    while (processed < o.InboxBatchSize && await processor.ProcessNextAsync(stoppingToken))
                        processed++;
                }
                failures = 0;

                if (processed > 0)
                {
                    outboxSignal.Notify();
                    continue; // pode haver mais
                }
                await inboxSignal.WaitAsync(idle, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                failures++;
                var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(failures, 5))));
                logger.LogError(ex, "Erro no processamento da Inbox; aguardando {Delay}", delay);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }
}
