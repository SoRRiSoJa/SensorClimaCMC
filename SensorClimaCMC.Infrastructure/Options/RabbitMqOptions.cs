using System.ComponentModel.DataAnnotations;

namespace SensorClimaCMC.Infrastructure.Options;

/// <summary>Seção <c>RabbitMq</c>.</summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    [Required] public string HostName { get; set; } = "localhost";
    [Range(1, 65535)] public int Port { get; set; } = 5672;
    [Required] public string UserName { get; set; } = "admin";
    [Required] public string Password { get; set; } = string.Empty;
    [Required] public string VirtualHost { get; set; } = "/";
    public string ClientName { get; set; } = "SensorClimaCMC";

    /// <summary>Exchange onde o plugin MQTT publica (tópico "a/b/c" vira routing key "a.b.c").</summary>
    [Required] public string MqttExchange { get; set; } = "amq.topic";
    /// <summary>Binding das leituras do firmware: tópico <c>sensors/readings/{type}</c>.</summary>
    [Required] public string MqttRoutingKey { get; set; } = "sensors.readings.#";
    /// <summary>Fila durável consumida pelo Worker.</summary>
    [Required] public string IngestQueue { get; set; } = "sensorclima.readings.ingest";
    /// <summary>Exchange (topic) de eventos de integração publicados via Outbox.</summary>
    [Required] public string EventsExchange { get; set; } = "sensorclima.events";

    [Range(1, 10_000)] public ushort PrefetchCount { get; set; } = 50;
    /// <summary>Declara exchanges/filas/bindings na subida (idempotente).</summary>
    public bool DeclareTopology { get; set; } = true;
}
