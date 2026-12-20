using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Messaging;

/// <summary>
/// Inbox Pattern: mensagem recebida do broker, gravada antes do ack.
/// <see cref="MessageId"/> é único → reentregas do broker não geram duplicidade.
/// </summary>
public sealed class InboxMessage
{
    public const int MaxErrorLength = 4000;

    private InboxMessage() { } // Dapper

    public Guid Id { get; private set; }
    public string MessageId { get; private set; } = string.Empty;
    public string Source { get; private set; } = string.Empty;
    public string Topic { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public InboxMessageStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTime ReceivedAt { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }

    public static InboxMessage Create(string messageId, string source, string topic, string payload, DateTime receivedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
        return new InboxMessage
        {
            Id = Guid.CreateVersion7(receivedAt),
            MessageId = messageId,
            Source = source,
            Topic = topic,
            Payload = payload,
            Status = InboxMessageStatus.Pending,
            ReceivedAt = receivedAt,
            NextAttemptAt = receivedAt
        };
    }

    public void MarkProcessed(DateTime now)
    {
        Status = InboxMessageStatus.Processed;
        Attempts++;
        LastError = null;
        ProcessedAt = now;
    }

    /// <summary>Erro de negócio (payload inválido): não adianta tentar de novo.</summary>
    public void MarkFailed(string error, DateTime now)
    {
        Status = InboxMessageStatus.Failed;
        Attempts++;
        LastError = Trim(error);
        ProcessedAt = now;
    }

    /// <summary>Falha transitória: agenda nova tentativa ou envia para dead-letter.</summary>
    public void ScheduleRetry(string error, DateTime now, RetryPolicy policy)
    {
        Attempts++;
        LastError = Trim(error);
        if (Attempts >= policy.MaxAttempts)
        {
            Status = InboxMessageStatus.DeadLetter;
            ProcessedAt = now;
            return;
        }
        Status = InboxMessageStatus.Pending;
        NextAttemptAt = now + policy.DelayFor(Attempts);
    }

    /// <summary>Reprocessamento manual de uma mensagem com falha.</summary>
    public bool Requeue(DateTime now)
    {
        if (Status is not (InboxMessageStatus.Failed or InboxMessageStatus.DeadLetter)) return false;
        Status = InboxMessageStatus.Pending;
        Attempts = 0;
        NextAttemptAt = now;
        ProcessedAt = null;
        return true;
    }

    private static string Trim(string error) => error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
}
