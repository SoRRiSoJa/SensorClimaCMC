using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SensorClimaCMC.Contracts.Realtime;
using SensorClimaCMC.Infrastructure.Messaging;
using SensorClimaCMC.Infrastructure.Options;

namespace SensorClimaCMC.API.Realtime;

/// <summary>
/// Assina a exchange <c>sensorclima.events</c> (eventos publicados pelo Outbox do Worker) com uma fila
/// exclusiva e temporária por instância da API e repassa cada leitura aos clientes SignalR.
/// </summary>
internal sealed class ReadingEventsSubscriber(
    IRabbitMqConnectionProvider connectionProvider,
    IHubContext<ReadingsHub> hub,
    IOptions<RabbitMqOptions> options,
    ILogger<ReadingEventsSubscriber> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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
                await RabbitMqTopology.DeclareEventsAsync(channel, o, stoppingToken);

                var queue = await channel.QueueDeclareAsync(queue: string.Empty, durable: false, exclusive: true, autoDelete: true,
                    cancellationToken: stoppingToken);
                await channel.QueueBindAsync(queue.QueueName, o.EventsExchange, "reading.#", cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, ea) => ForwardAsync(ea, stoppingToken);
                await channel.BasicConsumeAsync(queue.QueueName, autoAck: true, consumer, stoppingToken);
                logger.LogInformation("Repassando eventos {Exchange} → SignalR {Hub}", o.EventsExchange, RealtimeContract.HubPath);
                attempt = 0;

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
                logger.LogWarning(ex, "Assinatura de eventos indisponível; nova tentativa em {Delay}", delay);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private async Task ForwardAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        try
        {
            var evt = JsonSerializer.Deserialize<ReadingRegisteredEvent>(Encoding.UTF8.GetString(ea.Body.Span), JsonOptions);
            if (evt is null) return;
            logger.LogDebug("Evento {ReadingId} ({Sensor} tipo {Type}) → clientes SignalR", evt.ReadingId, evt.SensorName, evt.Type);
            await hub.Clients.All.SendAsync(RealtimeContract.ReadingRegistered, evt, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Evento inválido em {RoutingKey}", ea.RoutingKey);
        }
    }
}
