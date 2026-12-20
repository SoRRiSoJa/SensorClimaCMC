using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Options;
using SensorClimaCMC.Domain.Messaging;

namespace SensorClimaCMC.Application.Ingestion;

public interface IInboxProcessor
{
    /// <summary>Processa a próxima mensagem pendente. Retorna <c>false</c> quando não há nada a processar.</summary>
    Task<bool> ProcessNextAsync(CancellationToken ct);
}

/// <summary>
/// Inbox Pattern + Retry:
/// <list type="bullet">
/// <item>Sucesso → leitura + outbox + Inbox=Processed em <b>uma</b> transação.</item>
/// <item>Falha de negócio (Result) → rollback e Inbox=Failed (sem retry).</item>
/// <item>Exceção (transitória) → rollback e nova tentativa com backoff exponencial; DeadLetter após MaxAttempts.</item>
/// </list>
/// </summary>
internal sealed class InboxProcessor(
    IUnitOfWork unitOfWork,
    IInboxRepository inbox,
    ISender sender,
    TimeProvider clock,
    IOptions<MessagingOptions> options,
    ILogger<InboxProcessor> logger) : IInboxProcessor
{
    private readonly RetryPolicy _retryPolicy = options.Value.ToRetryPolicy();

    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        InboxMessage? message = null;
        try
        {
            message = await inbox.ClaimNextPendingAsync(clock.GetUtcNow().UtcDateTime, ct);
            if (message is null)
            {
                await unitOfWork.CommitAsync(ct);
                return false;
            }

            var result = await sender.Send(
                new ProcessSensorMessageCommand(message.Id, message.Topic, message.Payload, message.ReceivedAt), ct);

            if (result.IsSuccess)
            {
                message.MarkProcessed(clock.GetUtcNow().UtcDateTime);
                await inbox.UpdateAsync(message, ct);
                await unitOfWork.CommitAsync(ct);
                return true;
            }

            await SafeRollbackAsync();
            logger.LogWarning("Mensagem {MessageId} rejeitada: {Error}. Payload: {Payload}", message.Id, result.Error, message.Payload);
            await UpdateInNewTransactionAsync(message.Id, m => m.MarkFailed(result.Error.ToString(), clock.GetUtcNow().UtcDateTime), ct);
            return true;
        }
        catch (Exception ex) when (message is not null && !ct.IsCancellationRequested)
        {
            await SafeRollbackAsync();
            logger.LogError(ex, "Falha transitória ao processar mensagem {MessageId}; agendando nova tentativa", message.Id);
            await UpdateInNewTransactionAsync(message.Id, m => m.ScheduleRetry(ex.Message, clock.GetUtcNow().UtcDateTime, _retryPolicy), ct);
            return true;
        }
        catch
        {
            await SafeRollbackAsync();
            throw;
        }
    }

    private async Task UpdateInNewTransactionAsync(Guid id, Action<InboxMessage> change, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var fresh = await inbox.GetByIdAsync(id, ct);
            if (fresh is not null)
            {
                change(fresh);
                await inbox.UpdateAsync(fresh, ct);
            }
            await unitOfWork.CommitAsync(ct);
        }
        catch
        {
            await SafeRollbackAsync();
            throw;
        }
    }

    private async Task SafeRollbackAsync()
    {
        try
        {
            if (unitOfWork.HasActiveTransaction) await unitOfWork.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Rollback falhou (conexão provavelmente perdida)");
        }
    }
}
