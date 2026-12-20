using System.Text;
using MediatR;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SensorClimaCMC.Application.Ingestion;
using SensorClimaCMC.Infrastructure.Messaging;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.Worker.Services;

/// <summary>
/// Consome a fila durável <c>sensorclima.readings.ingest</c>, alimentada pelo plugin MQTT do RabbitMQ
/// (ESP32 publica em <c>sensors/readings/{type}</c> → exchange <c>amq.topic</c>, routing key <c>sensors.readings.{type}</c>).
/// Cada mensagem é gravada na Inbox e só então recebe ack. Se o banco falhar, a mensagem volta para a fila (nack/requeue).
/// Consumir via AMQP (e não como cliente MQTT) garante que nada se perde enquanto o Worker está parado.
/// </summary>
internal sealed class MqttIngestConsumer(
    IRabbitMqConnectionProvider connectionProvider,
    IServiceScopeFactory scopeFactory,
    InboxSignal inboxSignal,
    IOptions<RabbitMqOptions> options,
    ILogger<MqttIngestConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        var attempt = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connection = await connectionProvider.GetConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                if (o.DeclareTopology) await RabbitMqTopology.DeclareIngestAsync(channel, o, stoppingToken);
                await channel.BasicQosAsync(0, o.PrefetchCount, false, stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, ea) => HandleAsync(channel, ea, o.IngestQueue, stoppingToken);

                var tag = await channel.BasicConsumeAsync(o.IngestQueue, autoAck: false, consumer, stoppingToken);
                logger.LogInformation("Consumindo fila {Queue} (binding {Exchange} → {RoutingKey}), consumer {Tag}",
                    o.IngestQueue, o.MqttExchange, o.MqttRoutingKey, tag);
                attempt = 0;

                // Mantém vivo enquanto o canal estiver aberto (a recuperação automática reabre o consumer)
                while (!stoppingToken.IsCancellationRequested && !channel.IsClosed)
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                attempt++;
                var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(attempt, 5))));
                logger.LogWarning(ex, "Falha no consumidor RabbitMQ; nova tentativa em {Delay}", delay);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs ea, string queue, CancellationToken ct)
    {
        var payload = Encoding.UTF8.GetString(ea.Body.Span);
        var messageId = ResolveMessageId(ea, payload);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var result = await sender.Send(new ReceiveBrokerMessageCommand(messageId, queue, ea.RoutingKey, payload), ct);

            if (result.IsFailure)
                logger.LogWarning("Mensagem descartada ({Error}): {RoutingKey} {Payload}", result.Error, ea.RoutingKey, payload);
            else if (!result.Value)
                logger.LogDebug("Mensagem duplicada ignorada: {MessageId}", messageId);

            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
            inboxSignal.Notify();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Falha ao gravar mensagem na Inbox; devolvendo à fila");
            await Task.Delay(TimeSpan.FromSeconds(2), ct); // evita loop quente enquanto o banco está fora
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, ct);
        }
    }

    /// <summary>
    /// Id estável entre reentregas. O firmware (MQTT 3.1.1, QoS0) não envia id: usa-se o hash de
    /// routing key + payload + <c>timestamp_in_ms</c>, carimbado pelo broker na entrada
    /// (<c>message_interceptors.incoming.set_header_timestamp</c> em rabbitmq.conf) e preservado no requeue.
    /// </summary>
    internal static string ResolveMessageId(BasicDeliverEventArgs ea, string payload)
    {
        if (!string.IsNullOrWhiteSpace(ea.BasicProperties.MessageId))
            return ea.BasicProperties.MessageId;

        if (ea.BasicProperties.Headers?.TryGetValue("timestamp_in_ms", out var ts) == true && ts is not null)
        {
            var hash = System.Security.Cryptography.SHA256.HashData(
                Encoding.UTF8.GetBytes($"{ea.RoutingKey}\n{ts}\n{payload}"));
            return "mqtt-" + Convert.ToHexStringLower(hash.AsSpan(0, 16));
        }

        // Sem carimbo do broker não há como reconhecer uma reentrega
        return Guid.CreateVersion7().ToString();
    }
}
