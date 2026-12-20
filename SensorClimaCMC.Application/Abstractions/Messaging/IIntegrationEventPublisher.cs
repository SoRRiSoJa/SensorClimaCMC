namespace SensorClimaCMC.Application.Abstractions.Messaging;

/// <summary>Publica eventos de integração no broker (usado pelo OutboxDispatcher).</summary>
public interface IIntegrationEventPublisher
{
    /// <summary>Publica e aguarda a confirmação do broker (publisher confirms).</summary>
    Task PublishAsync(string routingKey, string type, Guid messageId, string jsonPayload, CancellationToken ct = default);
}
