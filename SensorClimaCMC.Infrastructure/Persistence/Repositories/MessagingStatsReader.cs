using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Repositories;

internal sealed class MessagingStatsReader(DbSession session, IOptions<DatabaseOptions> options)
    : RepositoryBase(session, options), IMessagingStatsReader
{
    public Task<MessagingStatsRow> GetStatsAsync(CancellationToken ct = default) =>
        QuerySingleAsync<MessagingStatsRow>("""
            WITH i AS (SELECT "Status", COUNT(*) AS c FROM "InboxMessages" GROUP BY "Status"),
                 o AS (SELECT "Status", COUNT(*) AS c FROM "OutboxMessages" GROUP BY "Status")
            SELECT
                COALESCE((SELECT c FROM i WHERE "Status" = 0), 0) AS "InboxPending",
                COALESCE((SELECT c FROM i WHERE "Status" = 1), 0) AS "InboxProcessed",
                COALESCE((SELECT c FROM i WHERE "Status" = 2), 0) AS "InboxFailed",
                COALESCE((SELECT c FROM i WHERE "Status" = 3), 0) AS "InboxDeadLetter",
                COALESCE((SELECT c FROM o WHERE "Status" = 0), 0) AS "OutboxPending",
                COALESCE((SELECT c FROM o WHERE "Status" = 1), 0) AS "OutboxProcessed",
                COALESCE((SELECT c FROM o WHERE "Status" = 2), 0) AS "OutboxDeadLetter",
                (SELECT "ReceivedAt" FROM "InboxMessages" ORDER BY "Id" DESC LIMIT 1) AS "LastReceivedAt",
                (SELECT MAX("ProcessedAt") FROM "InboxMessages" WHERE "Status" = 1) AS "LastProcessedAt"
            """, null, ct);
}
