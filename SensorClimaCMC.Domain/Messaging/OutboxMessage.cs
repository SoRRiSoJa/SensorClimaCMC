using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Messaging;

/// <summary>
/// Outbox Pattern: evento de integração gravado na mesma transação da alteração de estado
/// e publicado depois pelo OutboxDispatcher (garantia at-least-once).
/// </summary>
public sealed class OutboxMessage
{
    private OutboxMessage() { } // Dapper

    public Guid Id { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public string RoutingKey { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public OutboxMessageStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTime OccurredAt { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }

    public static OutboxMessage Create(string type, string routingKey, string payloadJson, DateTime occurredAt) => new()
    {
        Id = Guid.CreateVersion7(occurredAt),
        Type = type,
        RoutingKey = routingKey,
        Payload = payloadJson,
        Status = OutboxMessageStatus.Pending,
        OccurredAt = occurredAt,
        NextAttemptAt = occurredAt
    };

    public void MarkProcessed(DateTime now)
    {
        Status = OutboxMessageStatus.Processed;
        Attempts++;
        LastError = null;
        ProcessedAt = now;
    }

    public void ScheduleRetry(string error, DateTime now, RetryPolicy policy)
    {
        Attempts++;
        LastError = error.Length <= 4000 ? error : error[..4000];
        if (Attempts >= policy.MaxAttempts)
        {
            Status = OutboxMessageStatus.DeadLetter;
            ProcessedAt = now;
            return;
        }
        NextAttemptAt = now + policy.DelayFor(Attempts);
    }
}
