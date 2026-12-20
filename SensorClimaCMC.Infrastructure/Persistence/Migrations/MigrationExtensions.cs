using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Migrations;

public static class MigrationExtensions
{
    /// <summary>Aplica os scripts de banco se <c>Database:ApplyMigrationsOnStartup</c> = true.</summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        if (!services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ApplyMigrationsOnStartup) return;
        await services.GetRequiredService<DatabaseMigrator>().MigrateAsync(ct);
    }
}
