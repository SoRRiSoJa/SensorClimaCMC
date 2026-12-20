using Dapper;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Messaging;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Repositories;

internal sealed class InboxRepository(DbSession session, IOptions<DatabaseOptions> options)
    : RepositoryBase(session, options), IInboxRepository
{
    private const string Columns = """
        "Id", "MessageId", "Source", "Topic", "Payload", "Status", "Attempts", "LastError",
        "ReceivedAt", "NextAttemptAt", "ProcessedAt"
        """;

    public async Task<bool> TryAddAsync(InboxMessage m, CancellationToken ct = default) =>
        await ExecuteAsync($"""
            INSERT INTO "InboxMessages" ({Columns})
            VALUES (@Id, @MessageId, @Source, @Topic, @Payload, @Status, @Attempts, @LastError, @ReceivedAt, @NextAttemptAt, @ProcessedAt)
            ON CONFLICT ("MessageId") DO NOTHING
            """, Parameters(m), ct) == 1;

    public Task<InboxMessage?> ClaimNextPendingAsync(DateTime now, CancellationToken ct = default) =>
        QuerySingleOrDefaultAsync<InboxMessage>($"""
            SELECT {Columns} FROM "InboxMessages"
            WHERE "Status" = 0 AND "NextAttemptAt" <= @now
            ORDER BY "ReceivedAt"
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """, new { now }, ct);

    public Task<InboxMessage?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        QuerySingleOrDefaultAsync<InboxMessage>($"""SELECT {Columns} FROM "InboxMessages" WHERE "Id" = @id""", new { id }, ct);

    public Task UpdateAsync(InboxMessage m, CancellationToken ct = default) => ExecuteAsync("""
        UPDATE "InboxMessages"
        SET "Status" = @Status, "Attempts" = @Attempts, "LastError" = @LastError,
            "NextAttemptAt" = @NextAttemptAt, "ProcessedAt" = @ProcessedAt
        WHERE "Id" = @Id
        """, Parameters(m), ct);

    public async Task<IReadOnlyList<InboxMessage>> ListByStatusAsync(IReadOnlyCollection<InboxMessageStatus> statuses, int limit, CancellationToken ct = default) =>
        (await QueryAsync<InboxMessage>($"""
            SELECT {Columns} FROM "InboxMessages"
            WHERE "Status" = ANY(@statuses)
            ORDER BY "ReceivedAt" DESC
            LIMIT @limit
            """, new { statuses = statuses.Select(s => (int)s).ToArray(), limit }, ct)).AsList();

    public async Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken ct = default)
    {
        var total = 0;
        int removed;
        do
        {
            removed = await ExecuteAsync("""
                DELETE FROM "InboxMessages" WHERE "Id" IN (
                    SELECT "Id" FROM "InboxMessages"
                    WHERE "Status" = 1 AND "ProcessedAt" < @cutoff
                    LIMIT 5000)
                """, new { cutoff }, ct);
            total += removed;
        } while (removed > 0 && !ct.IsCancellationRequested);
        return total;
    }

    private static object Parameters(InboxMessage m) => new
    {
        m.Id, m.MessageId, m.Source, m.Topic, m.Payload, Status = (int)m.Status, m.Attempts, m.LastError,
        m.ReceivedAt, m.NextAttemptAt, m.ProcessedAt
    };
}
