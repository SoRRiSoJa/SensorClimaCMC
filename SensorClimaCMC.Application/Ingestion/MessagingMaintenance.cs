using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Options;

namespace SensorClimaCMC.Application.Ingestion;

public interface IMessagingMaintenance
{
    Task PurgeAsync(CancellationToken ct);
}

/// <summary>Remove mensagens já processadas de Inbox/Outbox mais antigas que a retenção configurada.</summary>
internal sealed class MessagingMaintenance(
    IInboxRepository inbox,
    IOutboxRepository outbox,
    TimeProvider clock,
    IOptions<MessagingOptions> options,
    ILogger<MessagingMaintenance> logger) : IMessagingMaintenance
{
    public async Task PurgeAsync(CancellationToken ct)
    {
        var days = options.Value.RetentionDays;
        if (days <= 0) return;

        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-days);
        var inboxRemoved = await inbox.DeleteProcessedOlderThanAsync(cutoff, ct);
        var outboxRemoved = await outbox.DeleteProcessedOlderThanAsync(cutoff, ct);
        if (inboxRemoved + outboxRemoved > 0)
            logger.LogInformation("Retenção: {Inbox} inbox e {Outbox} outbox removidas (anteriores a {Cutoff:O})", inboxRemoved, outboxRemoved, cutoff);
    }
}
