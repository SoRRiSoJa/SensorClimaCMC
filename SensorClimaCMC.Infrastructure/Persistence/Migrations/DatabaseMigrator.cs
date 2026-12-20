using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence.Migrations;

/// <summary>
/// Migrator SQL simples (sem EF Core): aplica, em ordem de nome, os scripts embarcados
/// <c>Migrations.V*.sql</c> (database/Tabelas_novo.sql = V0001 + database/migrations/*.sql) ainda não
/// registrados em <c>"__SchemaHistory"</c>. Um advisory lock impede execução concorrente (API + Worker).
/// </summary>
public sealed class DatabaseMigrator(NpgsqlDataSource dataSource, IOptions<DatabaseOptions> options, ILogger<DatabaseMigrator> logger)
{
    private const long AdvisoryLockKey = 0x5343_434D_4300; // "SCCMC"
    private const string ResourcePrefix = "Migrations.";

    public async Task MigrateAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenWithRetryAsync(ct);

        await ExecuteAsync(connection, null, $"SELECT pg_advisory_lock({AdvisoryLockKey})", ct);
        try
        {
            await ExecuteAsync(connection, null, """
                CREATE TABLE IF NOT EXISTS "__SchemaHistory" (
                    "ScriptName" VARCHAR(200) PRIMARY KEY,
                    "Checksum"   VARCHAR(64)  NOT NULL,
                    "AppliedAt"  TIMESTAMPTZ  NOT NULL DEFAULT now())
                """, ct);

            var applied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            await using (var cmd = new NpgsqlCommand("""SELECT "ScriptName", "Checksum" FROM "__SchemaHistory" """, connection))
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct)) applied[reader.GetString(0)] = reader.GetString(1);
            }

            foreach (var (name, sql) in LoadScripts())
            {
                var checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
                if (applied.TryGetValue(name, out var existing))
                {
                    if (!string.Equals(existing, checksum, StringComparison.OrdinalIgnoreCase))
                        logger.LogWarning("Script {Script} já aplicado mas foi alterado (checksum diferente). Crie um novo script de migração.", name);
                    continue;
                }

                logger.LogInformation("Aplicando script de banco {Script}", name);
                await using var tx = await connection.BeginTransactionAsync(ct);
                await ExecuteAsync(connection, tx, sql, ct);
                await using (var insert = new NpgsqlCommand(
                    """INSERT INTO "__SchemaHistory" ("ScriptName", "Checksum") VALUES (@n, @c)""", connection, tx))
                {
                    insert.Parameters.AddWithValue("n", name);
                    insert.Parameters.AddWithValue("c", checksum);
                    await insert.ExecuteNonQueryAsync(ct);
                }
                await tx.CommitAsync(ct);
            }
            logger.LogInformation("Banco de dados atualizado");
        }
        finally
        {
            await ExecuteAsync(connection, null, $"SELECT pg_advisory_unlock({AdvisoryLockKey})", CancellationToken.None);
        }
    }

    internal static IEnumerable<(string Name, string Sql)> LoadScripts()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                     .Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            yield return (resource[ResourcePrefix.Length..], reader.ReadToEnd());
        }
    }

    private async Task<NpgsqlConnection> OpenWithRetryAsync(CancellationToken ct)
    {
        var retries = options.Value.StartupConnectRetries;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await dataSource.OpenConnectionAsync(ct);
            }
            catch (Exception ex) when (attempt < retries && ex is NpgsqlException or TimeoutException or System.Net.Sockets.SocketException)
            {
                logger.LogWarning("Banco indisponível (tentativa {Attempt}/{Max}): {Message}", attempt, retries, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(2 * attempt, 10)), ct);
            }
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? tx, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, connection, tx) { CommandTimeout = 600 };
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
