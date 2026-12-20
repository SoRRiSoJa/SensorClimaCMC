using System.Data;
using Npgsql;
using SensorClimaCMC.Application.Abstractions.Persistence;

namespace SensorClimaCMC.Infrastructure.Persistence;

/// <summary>
/// Sessão de banco por escopo (Scoped): uma conexão do pool e, opcionalmente, uma transação
/// compartilhada por todos os repositórios do escopo. Implementa <see cref="IUnitOfWork"/>.
/// </summary>
internal sealed class DbSession(NpgsqlDataSource dataSource) : IUnitOfWork, IAsyncDisposable, IDisposable
{
    private NpgsqlConnection? _connection;

    public NpgsqlTransaction? Transaction { get; private set; }
    public bool HasActiveTransaction => Transaction is not null;

    public async ValueTask<NpgsqlConnection> GetConnectionAsync(CancellationToken ct = default)
    {
        if (_connection is { State: ConnectionState.Open }) return _connection;

        if (_connection is not null)
        {
            // Conexão quebrada (ex.: banco reiniciado): descarta e abre outra
            Transaction = null;
            await _connection.DisposeAsync();
        }
        _connection = await dataSource.OpenConnectionAsync(ct);
        return _connection;
    }

    /// <summary>Descarta a conexão atual (quebrada); a próxima chamada abre uma nova.</summary>
    public async ValueTask ResetConnectionAsync()
    {
        await DisposeTransactionAsync();
        if (_connection is not null)
        {
            NpgsqlConnection.ClearPool(_connection); // outras conexões ociosas provavelmente também morreram
            try { await _connection.DisposeAsync(); } catch { /* já quebrada */ }
            _connection = null;
        }
    }

    public async Task BeginTransactionAsync(CancellationToken ct = default)
    {
        if (Transaction is not null) throw new InvalidOperationException("Já existe uma transação ativa nesta sessão.");
        var connection = await GetConnectionAsync(ct);
        Transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
    }

    public async Task CommitAsync(CancellationToken ct = default)
    {
        var tx = Transaction ?? throw new InvalidOperationException("Nenhuma transação ativa.");
        try { await tx.CommitAsync(ct); }
        finally { await DisposeTransactionAsync(); }
    }

    public async Task RollbackAsync(CancellationToken ct = default)
    {
        var tx = Transaction;
        if (tx is null) return;
        try { await tx.RollbackAsync(ct); }
        finally { await DisposeTransactionAsync(); }
    }

    private async ValueTask DisposeTransactionAsync()
    {
        if (Transaction is null) return;
        await Transaction.DisposeAsync();
        Transaction = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeTransactionAsync();
        if (_connection is not null) await _connection.DisposeAsync();
        _connection = null;
    }

    public void Dispose()
    {
        Transaction?.Dispose();
        Transaction = null;
        _connection?.Dispose();
        _connection = null;
    }
}
