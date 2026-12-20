using Microsoft.AspNetCore.SignalR;

namespace SensorClimaCMC.API.Realtime;

/// <summary>
/// Hub SignalR em <c>/hubs/readings</c>. O servidor envia <c>ReadingRegistered</c> (ReadingRegisteredEvent)
/// para todos os clientes; opcionalmente o cliente pode assinar apenas um sensor.
/// </summary>
public sealed class ReadingsHub : Hub
{
    public static string SensorGroup(Guid sensorId) => $"sensor:{sensorId}";

    public Task SubscribeSensor(Guid sensorId) => Groups.AddToGroupAsync(Context.ConnectionId, SensorGroup(sensorId));

    public Task UnsubscribeSensor(Guid sensorId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, SensorGroup(sensorId));
}
