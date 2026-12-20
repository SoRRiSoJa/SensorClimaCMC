using System.Text.Json;
using FluentValidation;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Mappings;
using SensorClimaCMC.Contracts.Realtime;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Messaging;

namespace SensorClimaCMC.Application.Ingestion;

/// <summary>
/// Inbox — passo 2: transforma a mensagem do firmware em <see cref="Reading"/>, cria o sensor se necessário
/// e grava o evento <see cref="ReadingRegisteredEvent"/> no Outbox — tudo na mesma transação.
/// </summary>
public sealed record ProcessSensorMessageCommand(Guid InboxMessageId, string Topic, string Payload, DateTime ReceivedAt)
    : ICommand<ReadingRegisteredEvent>;

internal sealed class ProcessSensorMessageCommandValidator : AbstractValidator<ProcessSensorMessageCommand>
{
    public ProcessSensorMessageCommandValidator()
    {
        RuleFor(x => x.InboxMessageId).NotEmpty();
        RuleFor(x => x.Topic).NotEmpty();
        RuleFor(x => x.Payload).NotEmpty().MaximumLength(16 * 1024);
        RuleFor(x => x.ReceivedAt).Must(d => d.Kind == DateTimeKind.Utc).WithMessage("ReceivedAt deve estar em UTC.");
    }
}

internal sealed class ProcessSensorMessageCommandHandler(
    ISensorRepository sensors,
    IReadingRepository readings,
    IOutboxRepository outbox,
    TimeProvider clock) : ICommandHandler<ProcessSensorMessageCommand, ReadingRegisteredEvent>
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<ReadingRegisteredEvent>> Handle(ProcessSensorMessageCommand request, CancellationToken ct)
    {
        var parsed = SensorPayloadParser.Parse(request.Topic, request.Payload);
        if (parsed.IsFailure) return parsed.Error;
        var data = parsed.Value;

        var now = clock.GetUtcNow().UtcDateTime;
        var existing = await sensors.GetByNameAsync(data.Description, ct);
        var sensorResult = existing is not null ? existing : Sensor.Create(data.Description, now);
        if (sensorResult.IsFailure) return sensorResult.Error;
        var sensor = sensorResult.Value;

        // Valida a leitura antes de persistir um sensor novo
        var readingResult = Reading.Create(sensor, data.Type, data.Value, request.ReceivedAt, request.InboxMessageId);
        if (readingResult.IsFailure) return readingResult.Error;

        if (existing is null)
        {
            var persisted = await sensors.AddOrGetAsync(sensor, ct);
            if (persisted.Id != sensor.Id) // outro processo criou o mesmo sensor
            {
                sensor = persisted;
                readingResult = Reading.Create(sensor, data.Type, data.Value, request.ReceivedAt, request.InboxMessageId);
                if (readingResult.IsFailure) return readingResult.Error;
            }
        }

        var reading = readingResult.Value;
        await readings.AddAsync(reading, ct);
        sensor.RegisterReading(reading.RegisterDate);
        await sensors.UpdateLastReadingAtAsync(sensor.Id, reading.RegisterDate, ct);

        var integrationEvent = reading.ToRegisteredEvent(sensor);
        await outbox.AddAsync(OutboxMessage.Create(
            ReadingRegisteredEvent.EventType,
            ReadingRegisteredEvent.EventType,
            JsonSerializer.Serialize(integrationEvent, JsonOptions),
            now), ct);

        return integrationEvent;
    }
}
