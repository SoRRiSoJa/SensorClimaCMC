using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Messaging;

public interface IRabbitMqConnectionProvider
{
    /// <summary>Conexão compartilhada (thread-safe, com recuperação automática). Criada sob demanda.</summary>
    Task<IConnection> GetConnectionAsync(CancellationToken ct = default);
    bool IsConnected { get; }
}

/// <summary>Singleton: uma conexão AMQP por processo; canais são criados por consumidor/publicador.</summary>
internal sealed class RabbitMqConnectionProvider(IOptions<RabbitMqOptions> options, ILogger<RabbitMqConnectionProvider> logger)
    : IRabbitMqConnectionProvider, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public bool IsConnected => _connection is { IsOpen: true };

    public async Task<IConnection> GetConnectionAsync(CancellationToken ct = default)
    {
        if (_connection is { IsOpen: true }) return _connection;

        await _gate.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true }) return _connection;
            if (_connection is not null) await _connection.DisposeAsync();

            var o = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = o.HostName,
                Port = o.Port,
                UserName = o.UserName,
                Password = o.Password,
                VirtualHost = o.VirtualHost,
                ClientProvidedName = o.ClientName,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true,
                NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
                RequestedHeartbeat = TimeSpan.FromSeconds(30)
            };
            _connection = await factory.CreateConnectionAsync(ct);
            logger.LogInformation("Conectado ao RabbitMQ {Host}:{Port} vhost {VHost}", o.HostName, o.Port, o.VirtualHost);
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            try { await _connection.CloseAsync(); } catch { /* encerrando */ }
            await _connection.DisposeAsync();
        }
        _gate.Dispose();
    }
}
