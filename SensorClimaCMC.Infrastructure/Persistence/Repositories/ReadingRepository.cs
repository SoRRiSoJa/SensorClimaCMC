using System.Text;
using Dapper;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Repositories;

internal sealed class ReadingRepository(DbSession session, IOptions<DatabaseOptions> options)
    : RepositoryBase(session, options), IReadingRepository
{
    public Task AddAsync(Reading reading, CancellationToken ct = default) => ExecuteAsync("""
        INSERT INTO "Readings" ("Id", "SensorId", "Description", "Type", "Value", "RawValue", "RegisterDate", "InboxMessageId")
        VALUES (@Id, @SensorId, @Description, @Type, @Value, @RawValue, @RegisterDate, @InboxMessageId)
        """, new
    {
        reading.Id, reading.SensorId, reading.Description, Type = (int)reading.Type, reading.Value,
        reading.RawValue, reading.RegisterDate, reading.InboxMessageId
    }, ct);

    public async Task<IReadOnlyList<Reading>> GetLatestBySensorAsync(Guid sensorId, CancellationToken ct = default) =>
        (await QueryAsync<Reading>("""
            SELECT r."Id", r."SensorId", r."Description", r."Type", r."Value", r."RawValue", r."RegisterDate", r."InboxMessageId"
            FROM "ReadingTypes" t
            CROSS JOIN LATERAL (
                SELECT x.* FROM "Readings" x
                WHERE x."SensorId" = @sensorId AND x."Type" = t."Id"
                ORDER BY x."RegisterDate" DESC
                LIMIT 1) r
            ORDER BY r."Type"
            """, new { sensorId }, ct)).AsList();

    public async Task<(IReadOnlyList<ReadingRow> Items, long Total)> GetPagedAsync(ReadingFilter filter, CancellationToken ct = default)
    {
        var where = new StringBuilder("WHERE 1 = 1");
        var p = new DynamicParameters();
        if (filter.SensorId is { } sensorId) { where.Append(""" AND r."SensorId" = @sensorId"""); p.Add("sensorId", sensorId); }
        if (filter.Type is { } type) { where.Append(""" AND r."Type" = @type"""); p.Add("type", type); }
        if (filter.From is { } from) { where.Append(""" AND r."RegisterDate" >= @from"""); p.Add("from", from); }
        if (filter.To is { } to) { where.Append(""" AND r."RegisterDate" <= @to"""); p.Add("to", to); }
        p.Add("limit", filter.PageSize);
        p.Add("offset", (filter.Page - 1) * filter.PageSize);

        var total = await ExecuteScalarAsync<long>($"""SELECT COUNT(*) FROM "Readings" r {where}""", p, ct);
        var items = await QueryAsync<ReadingRow>($"""
            SELECT r."Id", r."SensorId", r."Description", r."Type", t."Name" AS "TypeName", t."Unit",
                   r."Value", r."RawValue", r."RegisterDate"
            FROM "Readings" r
            JOIN "ReadingTypes" t ON t."Id" = r."Type"
            {where}
            ORDER BY r."RegisterDate" DESC, r."Id" DESC
            LIMIT @limit OFFSET @offset
            """, p, ct);
        return (items.AsList(), total);
    }

    public async Task<IReadOnlyList<LatestReadingRow>> GetLatestAsync(Guid? sensorId, bool activeOnly, CancellationToken ct = default)
    {
        var where = new StringBuilder("WHERE 1 = 1");
        var p = new DynamicParameters();
        if (sensorId is { } id) { where.Append(""" AND s."Id" = @sensorId"""); p.Add("sensorId", id); }
        if (activeOnly) where.Append(""" AND s."IsActive" """);

        return (await QueryAsync<LatestReadingRow>($"""
            SELECT s."Id" AS "SensorId", s."Name" AS "SensorName", COALESCE(s."Model", 'Unknown') AS "SensorModel",
                   s."Location" AS "SensorLocation", s."IsActive" AS "SensorIsActive", s."LastReadingAt" AS "SensorLastReadingAt",
                   t."Id" AS "Type", t."Name" AS "TypeName", t."Unit" AS "Unit", r."Value" AS "Value", r."RegisterDate" AS "RegisterDate"
            FROM "Sensors" s
            CROSS JOIN "ReadingTypes" t
            CROSS JOIN LATERAL (
                SELECT x."Value", x."RegisterDate" FROM "Readings" x
                WHERE x."SensorId" = s."Id" AND x."Type" = t."Id"
                ORDER BY x."RegisterDate" DESC
                LIMIT 1) r
            {where}
            ORDER BY s."Name", t."Id"
            """, p, ct)).AsList();
    }

    public async Task<IReadOnlyList<SeriesPointRow>> GetSeriesAsync(Guid sensorId, SensorReadingType type, DateTime from, DateTime to,
        int bucketSeconds, CancellationToken ct = default) =>
        (await QueryAsync<SeriesPointRow>("""
            SELECT date_bin(make_interval(secs => @bucketSeconds), r."RegisterDate", TIMESTAMPTZ '2000-01-01 00:00:00+00') AS "Bucket",
                   ROUND(AVG(r."Value"), 4) AS "Avg",
                   MIN(r."Value") AS "Min",
                   MAX(r."Value") AS "Max",
                   COUNT(*)::int AS "Count"
            FROM "Readings" r
            WHERE r."SensorId" = @sensorId AND r."Type" = @type
              AND r."RegisterDate" >= @from AND r."RegisterDate" <= @to
            GROUP BY 1
            ORDER BY 1
            """, new { sensorId, type = (int)type, from, to, bucketSeconds }, ct)).AsList();

    public Task<ReadingStatsRow> GetStatsAsync(Guid sensorId, SensorReadingType type, DateTime from, DateTime to, CancellationToken ct = default) =>
        QuerySingleAsync<ReadingStatsRow>("""
            WITH f AS (
                SELECT r."Value", r."RegisterDate" FROM "Readings" r
                WHERE r."SensorId" = @sensorId AND r."Type" = @type
                  AND r."RegisterDate" >= @from AND r."RegisterDate" <= @to)
            SELECT COUNT(*) AS "Count",
                   MIN(f."Value") AS "Min",
                   MAX(f."Value") AS "Max",
                   ROUND(AVG(f."Value"), 4) AS "Avg",
                   (SELECT l."Value" FROM f l ORDER BY l."RegisterDate" DESC LIMIT 1) AS "Last",
                   MAX(f."RegisterDate") AS "LastAt"
            FROM f
            """, new { sensorId, type = (int)type, from, to }, ct);
}
