using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Repositories;

internal sealed class ReadingTypeRepository(DbSession session, IOptions<DatabaseOptions> options)
    : RepositoryBase(session, options), IReadingTypeRepository
{
    public async Task<IReadOnlyList<ReadingTypeInfo>> GetAllAsync(CancellationToken ct = default) =>
        (await QueryAsync<ReadingTypeInfo>("""
            SELECT "Id", "Code", "Name", "Unit", "Decimals", "ScaleMin", "ScaleMax", "WarningLow", "WarningHigh"
            FROM "ReadingTypes" ORDER BY "Id"
            """, null, ct)).ToList();
}
