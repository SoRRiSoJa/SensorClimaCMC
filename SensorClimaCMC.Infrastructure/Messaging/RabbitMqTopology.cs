using RabbitMQ.Client;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Infrastructure.Messaging;

/// <summary>
/// Declarações idempotentes de exchanges/filas. Devem coincidir com infra/rabbitmq/definitions.json
/// (argumentos diferentes causam PRECONDITION_FAILED).
/// </summary>
public static class RabbitMqTopology
{
    /// <summary>Fila durável que recebe as leituras MQTT do firmware (amq.topic → sensors.readings.#).</summary>
    public static async Task DeclareIngestAsync(IChannel channel, RabbitMqOptions o, CancellationToken ct)
    {
        await channel.QueueDeclareAsync(o.IngestQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "classic" }, cancellationToken: ct);
        await channel.QueueBindAsync(o.IngestQueue, o.MqttExchange, o.MqttRoutingKey, cancellationToken: ct);
    }

    /// <summary>Exchange topic dos eventos de integração (Outbox → API/SignalR).</summary>
    public static Task DeclareEventsAsync(IChannel channel, RabbitMqOptions o, CancellationToken ct) =>
        channel.ExchangeDeclareAsync(o.EventsExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
}
