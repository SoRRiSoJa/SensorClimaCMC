namespace SensorClimaCMC.Contracts.Systems;

public sealed record MessagingStatsDto(
    long InboxPending,
    long InboxProcessed,
    long InboxFailed,
    long InboxDeadLetter,
    long OutboxPending,
    long OutboxProcessed,
    long OutboxDeadLetter,
    DateTime? LastReceivedAt,
    DateTime? LastProcessedAt);

public sealed record InboxMessageDto(
    Guid Id,
    string MessageId,
    string Topic,
    string Payload,
    string Status,
    int Attempts,
    string? LastError,
    DateTime ReceivedAt,
    DateTime? ProcessedAt);
