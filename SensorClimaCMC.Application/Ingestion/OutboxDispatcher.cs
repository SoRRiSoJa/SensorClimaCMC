using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Messaging;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Options;

namespace SensorClimaCMC.Application.Ingestion;

public interface IOutboxDispatcher
{
    /// <summary>Publica um lote de mensagens pendentes. Retorna quantas foram publicadas.</summary>
    Task<int> DispatchPendingAsync(CancellationToken ct);
}

/// <summary>
/// Outbox Pattern: lê eventos pendentes (FOR UPDATE SKIP LOCKED — seguro com várias instâncias),
/// publica no broker com confirmação e marca como processados. Entrega at-least-once:
/// os consumidores devem ser idempotentes (o evento carrega <c>ReadingId</c>).
/// </summary>
internal sealed class OutboxDispatcher(
    IUnitOfWork unitOfWork,
    IOutboxRepository outbox,
    IIntegrationEventPublisher publisher,
    TimeProvider clock,
    IOptions<MessagingOptions> options,
    ILogger<OutboxDispatcher> logger) : IOutboxDispatcher
{
    public async Task<int> DispatchPendingAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var policy = settings.ToRetryPolicy();
        var published = 0;

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var batch = await outbox.ClaimPendingAsync(settings.OutboxBatchSize, clock.GetUtcNow().UtcDateTime, ct);
            foreach (var message in batch)
            {
                try
                {
                    await publisher.PublishAsync(message.RoutingKey, message.Type, message.Id, message.Payload, ct);
                    message.MarkProcessed(clock.GetUtcNow().UtcDateTime);
                    await outbox.UpdateAsync(message, ct);
                    published++;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Falha ao publicar outbox {OutboxId}; nova tentativa agendada", message.Id);
                    message.ScheduleRetry(ex.Message, clock.GetUtcNow().UtcDateTime, policy);
                    await outbox.UpdateAsync(message, ct);
                    break; // broker indisponível: não consome tentativas do restante do lote
                }
            }
            await unitOfWork.CommitAsync(ct);
            return published;
        }
        catch
        {
            if (unitOfWork.HasActiveTransaction)
            {
                try { await unitOfWork.RollbackAsync(CancellationToken.None); }
                catch (Exception rollbackEx) { logger.LogDebug(rollbackEx, "Rollback do outbox falhou"); }
            }
            throw;
        }
    }
}
