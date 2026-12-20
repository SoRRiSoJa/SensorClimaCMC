using Dapper;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Domain.Messaging;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Repositories;

internal sealed class OutboxRepository(DbSession session, IOptions<DatabaseOptions> options)
    : RepositoryBase(session, options), IOutboxRepository
{
    private const string Columns = """
        "Id", "Type", "RoutingKey", "Payload"::text AS "Payload", "Status", "Attempts", "LastError",
        "OccurredAt", "NextAttemptAt", "ProcessedAt"
        """;

    public Task AddAsync(OutboxMessage m, CancellationToken ct = default) => ExecuteAsync("""
        INSERT INTO "OutboxMessages" ("Id", "Type", "RoutingKey", "Payload", "Status", "Attempts", "LastError", "OccurredAt", "NextAttemptAt", "ProcessedAt")
        VALUES (@Id, @Type, @RoutingKey, @Payload::jsonb, @Status, @Attempts, @LastError, @OccurredAt, @NextAttemptAt, @ProcessedAt)
        """, Parameters(m), ct);

    public async Task<IReadOnlyList<OutboxMessage>> ClaimPendingAsync(int batchSize, DateTime now, CancellationToken ct = default) =>
        (await QueryAsync<OutboxMessage>($"""
            SELECT {Columns} FROM "OutboxMessages"
            WHERE "Status" = 0 AND "NextAttemptAt" <= @now
            ORDER BY "OccurredAt"
            LIMIT @batchSize
            FOR UPDATE SKIP LOCKED
            """, new { now, batchSize }, ct)).AsList();

    public Task UpdateAsync(OutboxMessage m, CancellationToken ct = default) => ExecuteAsync("""
        UPDATE "OutboxMessages"
        SET "Status" = @Status, "Attempts" = @Attempts, "LastError" = @LastError,
            "NextAttemptAt" = @NextAttemptAt, "ProcessedAt" = @ProcessedAt
        WHERE "Id" = @Id
        """, Parameters(m), ct);

    public async Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken ct = default)
    {
        var total = 0;
        int removed;
        do
        {
            removed = await ExecuteAsync("""
                DELETE FROM "OutboxMessages" WHERE "Id" IN (
                    SELECT "Id" FROM "OutboxMessages"
                    WHERE "Status" = 1 AND "ProcessedAt" < @cutoff
                    LIMIT 5000)
                """, new { cutoff }, ct);
            total += removed;
        } while (removed > 0 && !ct.IsCancellationRequested);
        return total;
    }

    private static object Parameters(OutboxMessage m) => new
    {
        m.Id, m.Type, m.RoutingKey, m.Payload, Status = (int)m.Status, m.Attempts, m.LastError,
        m.OccurredAt, m.NextAttemptAt, m.ProcessedAt
    };
}
