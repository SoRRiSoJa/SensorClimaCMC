using System.ComponentModel.DataAnnotations;
using SensorClimaCMC.Domain.Messaging;

namespace SensorClimaCMC.Application.Options;

/// <summary>Configuração de Inbox/Outbox/Retry (seção <c>Messaging</c>).</summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    [Range(1, 1000)] public int InboxBatchSize { get; set; } = 100;
    [Range(50, 60_000)] public int InboxPollIntervalMs { get; set; } = 250;
    [Range(1, 1000)] public int OutboxBatchSize { get; set; } = 100;
    [Range(50, 60_000)] public int OutboxPollIntervalMs { get; set; } = 250;

    [Range(1, 100)] public int MaxAttempts { get; set; } = 8;
    [Range(1, 3600)] public int RetryBaseDelaySeconds { get; set; } = 2;
    [Range(1, 86_400)] public int RetryMaxDelaySeconds { get; set; } = 300;

    /// <summary>Mensagens processadas de Inbox/Outbox são apagadas após N dias (0 = nunca).</summary>
    [Range(0, 3650)] public int RetentionDays { get; set; } = 7;

    public RetryPolicy ToRetryPolicy() =>
        new(MaxAttempts, TimeSpan.FromSeconds(RetryBaseDelaySeconds), TimeSpan.FromSeconds(RetryMaxDelaySeconds));
}
