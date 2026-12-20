using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SensorClimaCMC.Worker.Services;

namespace SensorClimaCMC.Tests.Worker;

public class MessageIdTests
{
    private const string Payload = """{"Description":"BME280 - X","Type":4,"Value":5.00}""";

    private static BasicDeliverEventArgs Delivery(string routingKey, IDictionary<string, object?>? headers = null, string? messageId = null, bool redelivered = false) =>
        new("ctag", 1, redelivered, "amq.topic", routingKey,
            new BasicProperties { Headers = headers, MessageId = messageId },
            Encoding.UTF8.GetBytes(Payload), TestContext.Current.CancellationToken);

    private static Dictionary<string, object?> Stamp(long ms) => new() { ["timestamp_in_ms"] = ms };

    [Fact]
    public void Reentrega_da_mesma_mensagem_gera_o_mesmo_id() =>
        MqttIngestConsumer.ResolveMessageId(Delivery("sensors.readings.4", Stamp(1797794804264)), Payload)
            .ShouldBe(MqttIngestConsumer.ResolveMessageId(Delivery("sensors.readings.4", Stamp(1797794804264), redelivered: true), Payload));

    [Fact]
    public void Leituras_iguais_em_ciclos_diferentes_tem_ids_diferentes() =>
        MqttIngestConsumer.ResolveMessageId(Delivery("sensors.readings.4", Stamp(1797794804264)), Payload)
            .ShouldNotBe(MqttIngestConsumer.ResolveMessageId(Delivery("sensors.readings.4", Stamp(1797794806264)), Payload));

    [Fact]
    public void MessageId_AMQP_tem_prioridade() =>
        MqttIngestConsumer.ResolveMessageId(Delivery("sensors.readings.4", Stamp(1), "abc-123"), Payload).ShouldBe("abc-123");

    [Fact]
    public void Sem_carimbo_do_broker_gera_id_unico() =>
        MqttIngestConsumer.ResolveMessageId(Delivery("sensors.readings.4"), Payload)
            .ShouldNotBe(MqttIngestConsumer.ResolveMessageId(Delivery("sensors.readings.4"), Payload));
}
