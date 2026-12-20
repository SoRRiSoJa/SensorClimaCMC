namespace SensorClimaCMC.Contracts.Realtime;

/// <summary>
/// Evento de integração publicado pelo Worker (via Outbox) na exchange <c>sensorclima.events</c>
/// e repassado pela API aos clientes SignalR.
/// </summary>
public sealed record ReadingRegisteredEvent(
    Guid ReadingId,
    Guid SensorId,
    string SensorName,
    string Model,
    string? Location,
    int Type,
    string Unit,
    decimal Value,
    DateTime RegisterDate)
{
    public const string EventType = "reading.registered";
}
