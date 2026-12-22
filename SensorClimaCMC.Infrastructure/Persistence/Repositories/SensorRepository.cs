using Dapper;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Repositories;

internal sealed class SensorRepository(DbSession session, IOptions<DatabaseOptions> options)
    : RepositoryBase(session, options), ISensorRepository
{
    private const string SelectColumns = """
        SELECT "Id", "Name", COALESCE("Model", 'Unknown') AS "Model", "Location", "DeviceId",
               "IsActive", "CreatedAt", "UpdatedAt", "LastReadingAt", "RainMmPerTip"
        FROM "Sensors"
        """;

    public Task<Sensor?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        QuerySingleOrDefaultAsync<Sensor>($"""{SelectColumns} WHERE "Id" = @id""", new { id }, ct);

    public Task<Sensor?> GetByNameAsync(string name, CancellationToken ct = default) =>
        QuerySingleOrDefaultAsync<Sensor>($"""{SelectColumns} WHERE LOWER("Name") = LOWER(@name)""", new { name = name.Trim() }, ct);

    public async Task<IReadOnlyList<Sensor>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
        (await QueryAsync<Sensor>(
            $"""{SelectColumns} WHERE (NOT @activeOnly OR "IsActive") ORDER BY "Location" NULLS LAST, "Name" """,
            new { activeOnly }, ct)).AsList();

    public async Task<bool> ExistsByNameAsync(string name, Guid? exceptId, CancellationToken ct = default) =>
        await ExecuteScalarAsync<bool>(
            """SELECT EXISTS (SELECT 1 FROM "Sensors" WHERE LOWER("Name") = LOWER(@name) AND "Id" <> @exceptId)""",
            new { name, exceptId = exceptId ?? Guid.Empty }, ct);

    private const string InsertSql = """
        INSERT INTO "Sensors" ("Id", "Name", "Model", "Location", "DeviceId", "IsActive", "CreatedAt", "UpdatedAt", "LastReadingAt", "RainMmPerTip")
        VALUES (@Id, @Name, @Model, @Location, @DeviceId, @IsActive, @CreatedAt, @UpdatedAt, @LastReadingAt, @RainMmPerTip)
        """;

    private static object ToParameters(Sensor s) => new
    {
        s.Id, s.Name, Model = s.Model.ToString(), s.Location, s.DeviceId, s.IsActive, s.CreatedAt, s.UpdatedAt, s.LastReadingAt, s.RainMmPerTip
    };

    public Task AddAsync(Sensor sensor, CancellationToken ct = default) => ExecuteAsync(InsertSql, ToParameters(sensor), ct);

    public async Task<Sensor> AddOrGetAsync(Sensor sensor, CancellationToken ct = default)
    {
        var inserted = await ExecuteAsync($"""{InsertSql} ON CONFLICT (LOWER("Name")) DO NOTHING""", ToParameters(sensor), ct);
        if (inserted == 1) return sensor;
        return await GetByNameAsync(sensor.Name, ct)
               ?? throw new InvalidOperationException($"Sensor '{sensor.Name}' não encontrado após conflito de inserção.");
    }

    public Task UpdateAsync(Sensor sensor, CancellationToken ct = default) => ExecuteAsync("""
        UPDATE "Sensors"
        SET "Name" = @Name, "Model" = @Model, "Location" = @Location, "DeviceId" = @DeviceId,
            "IsActive" = @IsActive, "UpdatedAt" = @UpdatedAt, "RainMmPerTip" = @RainMmPerTip
        WHERE "Id" = @Id
        """, ToParameters(sensor), ct);

    public Task UpdateLastReadingAtAsync(Guid sensorId, DateTime at, CancellationToken ct = default) => ExecuteAsync("""
        UPDATE "Sensors" SET "LastReadingAt" = @at
        WHERE "Id" = @sensorId AND ("LastReadingAt" IS NULL OR "LastReadingAt" < @at)
        """, new { sensorId, at }, ct);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default) =>
        await ExecuteAsync("""DELETE FROM "Sensors" WHERE "Id" = @id""", new { id }, ct) > 0;
}
