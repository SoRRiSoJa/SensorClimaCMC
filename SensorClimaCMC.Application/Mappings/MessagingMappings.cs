using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Contracts.Systems;
using SensorClimaCMC.Domain.Messaging;

namespace SensorClimaCMC.Application.Mappings;

public static class MessagingMappings
{
    public static MessagingStatsDto ToDto(this MessagingStatsRow row) => new(
        row.InboxPending, row.InboxProcessed, row.InboxFailed, row.InboxDeadLetter,
        row.OutboxPending, row.OutboxProcessed, row.OutboxDeadLetter,
        row.LastReceivedAt, row.LastProcessedAt);

    public static InboxMessageDto ToDto(this InboxMessage message) => new(
        message.Id, message.MessageId, message.Topic, message.Payload, message.Status.ToString(),
        message.Attempts, message.LastError, message.ReceivedAt, message.ProcessedAt);
}
