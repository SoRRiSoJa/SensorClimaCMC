using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Ingestion;
using SensorClimaCMC.Contracts.Realtime;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Messaging;
using SensorClimaCMC.Tests.Fakers;

namespace SensorClimaCMC.Tests.Application;

public class ProcessSensorMessageHandlerTests
{
    private readonly ISensorRepository _sensors = Substitute.For<ISensorRepository>();
    private readonly IReadingRepository _readings = Substitute.For<IReadingRepository>();
    private readonly IOutboxRepository _outbox = Substitute.For<IOutboxRepository>();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(TestData.Now));
    private readonly ProcessSensorMessageCommandHandler _handler;

    public ProcessSensorMessageHandlerTests()
    {
        _handler = new ProcessSensorMessageCommandHandler(_sensors, _readings, _outbox, _clock);
        _sensors.AddOrGetAsync(Arg.Any<Sensor>(), Arg.Any<CancellationToken>()).Returns(c => c.Arg<Sensor>());
    }

    private static ProcessSensorMessageCommand Command(string json, string topic = "sensors.readings.1") =>
        new(Guid.CreateVersion7(), topic, json, TestData.Now);

    [Fact]
    public async Task Primeira_leitura_cria_sensor_grava_leitura_e_evento_no_outbox()
    {
        _sensors.GetByNameAsync("BME280 - ESCRITORIO", Arg.Any<CancellationToken>()).Returns((Sensor?)null);

        var result = await _handler.Handle(Command("""{"Description":"BME280 - ESCRITORIO","Type":3,"Value":101325.00}""", "sensors.readings.3"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Model.ShouldBe("BME280");
        result.Value.Value.ShouldBe(1013.25m);
        result.Value.Unit.ShouldBe("hPa");
        await _sensors.Received(1).AddOrGetAsync(Arg.Is<Sensor>(s => s.Model == SensorModel.BME280 && s.Location == "ESCRITORIO"), Arg.Any<CancellationToken>());
        await _readings.Received(1).AddAsync(Arg.Is<Reading>(r => r.Type == SensorReadingType.Pressure && r.RawValue == 101325m), Arg.Any<CancellationToken>());
        await _outbox.Received(1).AddAsync(Arg.Is<OutboxMessage>(o => o.Type == ReadingRegisteredEvent.EventType && o.Payload.Contains("\"value\":1013.25")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sensor_existente_e_reutilizado()
    {
        var existing = TestData.NewSensor(SensorModel.HDC1080);
        _sensors.GetByNameAsync(existing.Name, Arg.Any<CancellationToken>()).Returns(existing);

        var result = await _handler.Handle(Command($$"""{"Description":"{{existing.Name}}","Type":2,"Value":61.5}""", "sensors.readings.2"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.SensorId.ShouldBe(existing.Id);
        await _sensors.DidNotReceive().AddOrGetAsync(Arg.Any<Sensor>(), Arg.Any<CancellationToken>());
        await _sensors.Received(1).UpdateLastReadingAtAsync(existing.Id, TestData.Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Payload_invalido_nao_grava_nada()
    {
        var result = await _handler.Handle(Command("""{"Description":"BME280 - X","Type":1,"Value":nan}"""), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        await _sensors.DidNotReceive().AddOrGetAsync(Arg.Any<Sensor>(), Arg.Any<CancellationToken>());
        await _readings.DidNotReceive().AddAsync(Arg.Any<Reading>(), Arg.Any<CancellationToken>());
        await _outbox.DidNotReceive().AddAsync(Arg.Any<OutboxMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tipo_incompativel_com_modelo_novo_nao_cria_sensor()
    {
        _sensors.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((Sensor?)null);

        var result = await _handler.Handle(Command("""{"Description":"CCS811 - SALA","Type":1,"Value":22}"""), TestContext.Current.CancellationToken);

        result.Error.Code.ShouldBe("Reading.TypeNotSupported");
        await _sensors.DidNotReceive().AddOrGetAsync(Arg.Any<Sensor>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Corrida_na_criacao_usa_o_sensor_criado_por_outro_processo()
    {
        var winner = TestData.NewSensor(SensorModel.BME280, "SALA");
        _sensors.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((Sensor?)null);
        _sensors.AddOrGetAsync(Arg.Any<Sensor>(), Arg.Any<CancellationToken>()).Returns(winner);

        var result = await _handler.Handle(Command("""{"Description":"BME280 - SALA","Type":1,"Value":22}"""), TestContext.Current.CancellationToken);

        result.Value.SensorId.ShouldBe(winner.Id);
        await _readings.Received(1).AddAsync(Arg.Is<Reading>(r => r.SensorId == winner.Id), Arg.Any<CancellationToken>());
    }
}
