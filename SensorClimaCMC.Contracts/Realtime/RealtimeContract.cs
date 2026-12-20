namespace SensorClimaCMC.Contracts.Realtime;

/// <summary>Rotas e nomes de métodos do hub SignalR exposto pela API.</summary>
public static class RealtimeContract
{
    public const string HubPath = "/hubs/readings";

    /// <summary>Servidor → cliente: payload <see cref="ReadingRegisteredEvent"/>.</summary>
    public const string ReadingRegistered = "ReadingRegistered";
}
