using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Persistence;

/// <summary>
/// Base dos repositórios Dapper: SQL sempre parametrizado, usando a conexão/transação da sessão.
/// Fora de transação, uma falha transitória de conexão (ex.: banco reiniciado, conexão do pool
/// encerrada pelo servidor) é repetida uma vez com uma conexão nova.
/// </summary>
internal abstract class RepositoryBase(DbSession session, IOptions<DatabaseOptions> options)
{
    private readonly int _timeout = options.Value.CommandTimeoutSeconds;

    protected CommandDefinition Command(string sql, object? parameters, CancellationToken ct) =>
        new(sql, parameters, session.Transaction, _timeout, cancellationToken: ct);

    protected Task<IEnumerable<T>> QueryAsync<T>(string sql, object? parameters, CancellationToken ct) =>
        RunAsync(c => c.QueryAsync<T>(Command(sql, parameters, ct)), ct);

    protected Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object? parameters, CancellationToken ct) =>
        RunAsync(c => c.QuerySingleOrDefaultAsync<T>(Command(sql, parameters, ct)), ct);

    protected Task<T> QuerySingleAsync<T>(string sql, object? parameters, CancellationToken ct) =>
        RunAsync(c => c.QuerySingleAsync<T>(Command(sql, parameters, ct)), ct);

    protected Task<T?> ExecuteScalarAsync<T>(string sql, object? parameters, CancellationToken ct) =>
        RunAsync(c => c.ExecuteScalarAsync<T>(Command(sql, parameters, ct)), ct);

    protected Task<int> ExecuteAsync(string sql, object? parameters, CancellationToken ct) =>
        RunAsync(c => c.ExecuteAsync(Command(sql, parameters, ct)), ct);

    private async Task<T> RunAsync<T>(Func<NpgsqlConnection, Task<T>> action, CancellationToken ct)
    {
        var inTransaction = session.HasActiveTransaction;
        try
        {
            return await action(await session.GetConnectionAsync(ct));
        }
        catch (Exception ex) when (!inTransaction && IsConnectionFailure(ex))
        {
            await session.ResetConnectionAsync();
            return await action(await session.GetConnectionAsync(ct));
        }
    }

    internal static bool IsConnectionFailure(Exception ex) => ex switch
    {
        // 57P01 admin_shutdown, 57P02 crash_shutdown, 57P03 cannot_connect_now, 08xxx connection_exception
        PostgresException pg => pg.SqlState is "57P01" or "57P02" or "57P03" || pg.SqlState.StartsWith("08", StringComparison.Ordinal),
        NpgsqlException npg => npg.IsTransient,
        _ => false
    };
}
