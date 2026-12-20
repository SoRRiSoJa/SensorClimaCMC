using System.Text;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using SensorClimaCMC.Application.Abstractions.Messaging;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Messaging;

/// <summary>
/// Publica com <b>publisher confirms</b>: <c>BasicPublishAsync</c> só retorna após o ack do broker
/// (lança exceção em nack/retorno), garantindo que o Outbox só marque como processado o que chegou.
/// Singleton — o canal não é thread-safe, então o acesso é serializado.
/// </summary>
internal sealed class RabbitMqEventPublisher(IRabbitMqConnectionProvider provider, IOptions<RabbitMqOptions> options)
    : IIntegrationEventPublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync(string routingKey, string type, Guid messageId, string jsonPayload, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var channel = await GetChannelAsync(ct);
            var properties = new BasicProperties
            {
                MessageId = messageId.ToString(),
                Type = type,
                ContentType = "application/json",
                ContentEncoding = "utf-8",
                DeliveryMode = DeliveryModes.Persistent,
                Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
                AppId = options.Value.ClientName
            };
            await channel.BasicPublishAsync(options.Value.EventsExchange, routingKey, mandatory: false,
                basicProperties: properties, body: Encoding.UTF8.GetBytes(jsonPayload), cancellationToken: ct);
        }
        catch
        {
            await ResetChannelAsync();
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true }) return _channel;
        if (_channel is not null) await ResetChannelAsync();

        var connection = await provider.GetConnectionAsync(ct);
        _channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        if (options.Value.DeclareTopology) await RabbitMqTopology.DeclareEventsAsync(_channel, options.Value, ct);
        return _channel;
    }

    private async Task ResetChannelAsync()
    {
        if (_channel is null) return;
        try { await _channel.DisposeAsync(); } catch { /* canal já quebrado */ }
        _channel = null;
    }

    public async ValueTask DisposeAsync()
    {
        await ResetChannelAsync();
        _gate.Dispose();
    }
}
