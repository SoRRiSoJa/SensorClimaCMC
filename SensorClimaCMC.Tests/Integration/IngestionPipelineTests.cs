using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Features.Readings;
using SensorClimaCMC.Application.Features.Sensors;
using SensorClimaCMC.Application.Ingestion;
using SensorClimaCMC.Contracts.Realtime;
using SensorClimaCMC.Infrastructure.Persistence.Migrations;

namespace SensorClimaCMC.Tests.Integration;

/// <summary>Fluxo completo contra PostgreSQL real: Inbox → leitura + Outbox → publicação.</summary>
public class IngestionPipelineTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<bool> Receive(string messageId, string topic, string payload) =>
        (await db.SendAsync(new ReceiveBrokerMessageCommand(messageId, "test", topic, payload))).Value;

    private Task<bool> ProcessNext() =>
        db.InScopeAsync(sp => sp.GetRequiredService<IInboxProcessor>().ProcessNextAsync(Ct));

    private async Task DrainInbox() { while (await ProcessNext()) { } }

    [Fact]
    public async Task Migrator_e_idempotente()
    {
        await db.Services.GetRequiredService<DatabaseMigrator>().MigrateAsync(Ct);
        await db.Services.GetRequiredService<DatabaseMigrator>().MigrateAsync(Ct);

        (await db.ScalarAsync<long>("""SELECT COUNT(*) FROM "__SchemaHistory" """)).ShouldBe(3);
        (await db.ScalarAsync<long>("""SELECT COUNT(*) FROM "ReadingTypes" """)).ShouldBe(7);
    }

    [Fact]
    public async Task Mensagem_duplicada_entra_uma_unica_vez_na_inbox()
    {
        var id = $"dup-{Guid.NewGuid()}";
        const string payload = """{"Description":"BME280 - DUPLICADA","Type":1,"Value":21.5}""";

        (await Receive(id, "sensors.readings.1", payload)).ShouldBeTrue();
        (await Receive(id, "sensors.readings.1", payload)).ShouldBeFalse();

        (await db.ScalarAsync<long>("""SELECT COUNT(*) FROM "InboxMessages" WHERE "MessageId" = @id""", ("id", id))).ShouldBe(1);
    }

    [Fact]
    public async Task Leitura_valida_gera_sensor_leitura_outbox_e_evento_publicado()
    {
        var location = $"LAB{Random.Shared.Next(100_000)}";
        await Receive(Guid.NewGuid().ToString(), "sensors.readings.3", $$"""{"Description":"BME280 - {{location}}","Type":3,"Value":101200.50}""");
        await Receive(Guid.NewGuid().ToString(), "sensors.readings.1", $$"""{"Description":"BME280 - {{location}}","Type":1,"Value":"23.10"}""");
        await DrainInbox();

        var sensors = (await db.SendAsync(new GetSensorsQuery(ActiveOnly: false))).Value;
        var sensor = sensors.Single(s => s.Location == location);
        sensor.Model.ShouldBe("BME280");

        var latest = (await db.SendAsync(new GetLatestReadingsQuery(sensor.Id))).Value;
        latest.Single(r => r.Type == 3).Value.ShouldBe(1012.005m);
        latest.Single(r => r.Type == 1).Value.ShouldBe(23.10m);

        var raw = await db.ScalarAsync<decimal>("""SELECT "RawValue" FROM "Readings" WHERE "SensorId" = @id AND "Type" = 3""", ("id", sensor.Id));
        raw.ShouldBe(101200.50m);

        // Outbox → publisher (substituto) e marcado como processado
        var published = await db.InScopeAsync(sp => sp.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(Ct));
        published.ShouldBeGreaterThanOrEqualTo(2);
        await db.Publisher.Received().PublishAsync(Arg.Any<string>(), ReadingRegisteredEvent.EventType, Arg.Any<Guid>(),
            Arg.Is<string>(json => json.Contains(location)), Arg.Any<CancellationToken>());
        (await db.ScalarAsync<long>("""SELECT COUNT(*) FROM "OutboxMessages" WHERE "Status" = 0""")).ShouldBe(0);
    }

    [Fact]
    public async Task Payload_invalido_fica_Failed_sem_leitura_e_pode_ser_reprocessado()
    {
        var id = $"bad-{Guid.NewGuid()}";
        await Receive(id, "sensors.readings.1", """{"Description":"BME280 - FALHA","Type":1,"Value":nan}""");
        await DrainInbox();

        (await db.ScalarAsync<int>("""SELECT "Status" FROM "InboxMessages" WHERE "MessageId" = @id""", ("id", id))).ShouldBe(2);
        (await db.ScalarAsync<long>("""SELECT COUNT(*) FROM "Sensors" WHERE "Name" = 'BME280 - FALHA'""")).ShouldBe(0);

        var inboxId = await db.ScalarAsync<Guid>("""SELECT "Id" FROM "InboxMessages" WHERE "MessageId" = @id""", ("id", id));
        (await db.SendAsync(new SensorClimaCMC.Application.Features.Systems.RetryInboxMessageCommand(inboxId))).IsSuccess.ShouldBeTrue();
        (await db.ScalarAsync<int>("""SELECT "Status" FROM "InboxMessages" WHERE "Id" = @id""", ("id", inboxId))).ShouldBe(0);
    }

    [Fact]
    public async Task Pluviometro_do_firmware_cria_sensor_RainGauge_e_rejeita_contador_fracionado()
    {
        var location = $"QUINTAL{Random.Shared.Next(100_000)}";
        await Receive(Guid.NewGuid().ToString(), "sensors.readings.8", $$"""{"Description":"PLUVIOMETRO - {{location}}","Type":8,"Value":1234.00}""");
        var bad = $"rain-{Guid.NewGuid()}";
        await Receive(bad, "sensors.readings.8", $$"""{"Description":"PLUVIOMETRO - {{location}}","Type":8,"Value":12.5}""");
        await DrainInbox();

        var sensor = (await db.SendAsync(new GetSensorsQuery(ActiveOnly: false))).Value.Single(s => s.Location == location);
        sensor.Model.ShouldBe("RainGauge");
        sensor.RainMmPerTip.ShouldBe(0.25m);
        (await db.SendAsync(new GetLatestReadingsQuery(sensor.Id))).Value.Single().Value.ShouldBe(1234m);
        (await db.ScalarAsync<int>("""SELECT "Status" FROM "InboxMessages" WHERE "MessageId" = @id""", ("id", bad))).ShouldBe(2);

        var snapshot = (await db.SendAsync(new GetSensorSnapshotQuery(sensor.Id))).Value;
        snapshot.RainGauge.ShouldNotBeNull();
        snapshot.RainGauge!.TotalTips.ShouldBe(1234m);
        snapshot.Bme280.ShouldBeNull();
    }

    [Fact]
    public async Task Serie_agregada_e_estatisticas_por_intervalo()
    {
        var name = $"HDC1080 - SERIE{Random.Shared.Next(100_000)}";
        for (var i = 0; i < 6; i++)
            await Receive(Guid.NewGuid().ToString(), "sensors.readings.1", $$"""{"Description":"{{name}}","Type":1,"Value":{{20 + i}}}""");
        await DrainInbox();

        var sensorId = await db.InScopeAsync(async sp => (await sp.GetRequiredService<ISensorRepository>().GetByNameAsync(name, Ct))!.Id);
        var now = DateTime.UtcNow;
        var stats = (await db.SendAsync(new GetReadingStatsQuery(sensorId, 1, now.AddHours(-1), now.AddMinutes(1)))).Value;

        stats.Count.ShouldBe(6L);
        stats.Min.ShouldBe(20m);
        stats.Max.ShouldBe(25m);
        decimal.Round(stats.Avg!.Value, 2).ShouldBe(22.5m);
    }

    [Fact]
    public async Task Ultima_mensagem_processada_continua_visivel_apos_remover_o_sensor()
    {
        var name = $"CCS811 - REMOVIDO{Random.Shared.Next(100_000)}";
        await Receive(Guid.NewGuid().ToString(), "sensors.readings.6", $$"""{"Description":"{{name}}","Type":6,"Value":612}""");
        await DrainInbox();

        var sensorId = await db.InScopeAsync(async sp => (await sp.GetRequiredService<ISensorRepository>().GetByNameAsync(name, Ct))!.Id);
        (await db.SendAsync(new DeleteSensorCommand(sensorId))).IsSuccess.ShouldBeTrue();

        var stats = (await db.SendAsync(new SensorClimaCMC.Application.Features.Systems.GetMessagingStatsQuery())).Value;
        var processedAt = await db.ScalarAsync<DateTime>("""SELECT MAX("ProcessedAt") FROM "InboxMessages" WHERE "Status" = 1""");
        stats.LastProcessedAt.ShouldNotBeNull();
        stats.LastProcessedAt!.Value.ShouldBe(processedAt, TimeSpan.FromMilliseconds(1));
    }
}
