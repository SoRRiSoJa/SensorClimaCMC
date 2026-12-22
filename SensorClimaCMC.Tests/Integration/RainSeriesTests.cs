using SensorClimaCMC.Application.Features.Rain;
using SensorClimaCMC.Application.Features.Sensors;
using SensorClimaCMC.Contracts.Rain;

namespace SensorClimaCMC.Tests.Integration;

/// <summary>Chuva calculada no PostgreSQL a partir do contador acumulado de basculadas (Type 8).</summary>
public class RainSeriesTests(PostgresFixture db)
{
    private static readonly DateTime T0 = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private async Task<Guid> NewGaugeAsync(params (int Minutes, decimal Total)[] reports)
    {
        var id = Guid.CreateVersion7();
        var name = $"PLUVIOMETRO - CHUVA{Random.Shared.Next(1_000_000)}";
        await db.ScalarAsync<object>("""
            INSERT INTO "Sensors" ("Id", "Name", "Model", "Location", "IsActive", "CreatedAt")
            VALUES (@id, @name, 'RainGauge', 'TESTE', TRUE, now())
            """, ("id", id), ("name", name));
        foreach (var (minutes, total) in reports)
            await db.ScalarAsync<object>("""
                INSERT INTO "Readings" ("Id", "SensorId", "Description", "Type", "Value", "RegisterDate")
                VALUES (uuidv7(), @id, @name, 8, @total, @at)
                """, ("id", id), ("name", name), ("total", total), ("at", T0.AddMinutes(minutes)));
        return id;
    }

    private async Task<RainSeriesDto> SeriesAsync(Guid id, int toMinutes = 60, int bucket = 900) =>
        (await db.SendAsync(new GetRainSeriesQuery(id, T0, T0.AddMinutes(toMinutes), bucket, T0))).Value;

    [Fact]
    public async Task Soma_incrementos_usando_o_total_anterior_ao_periodo_como_base_e_trata_reinicio_do_contador()
    {
        var id = await NewGaugeAsync(
            (-10, 100),  // antes do período: só referência
            (5, 100),    // sem chuva
            (10, 104),   // +4
            (12, 110),   // +6
            (30, 3),     // ESP32 zerou o contador: +3
            (40, 5));    // +2

        var rain = await SeriesAsync(id);

        rain.TotalTips.ShouldBe(15);
        rain.MmPerTip.ShouldBe(0.25m);
        rain.TotalMm.ShouldBe(3.75m);
        rain.LastTipAt.ShouldBe(T0.AddMinutes(40));
        rain.LastReportAt.ShouldBe(T0.AddMinutes(40));
        rain.Points.Select(p => (p.Bucket, p.Tips, p.Reports)).ShouldBe(
        [
            (T0, 10, 3),
            (T0.AddMinutes(30), 5, 2)   // 15–30 min: sem relato → ausente (≠ zero)
        ]);
    }

    [Fact]
    public async Task Intensidade_usa_os_ultimos_15_minutos_em_mm_por_hora()
    {
        var id = await NewGaugeAsync((0, 50), (20, 54), (31, 58), (44, 62));

        // até 45 min: janela 30–45 → base 54 (20 min) → +8 basculadas = 2 mm em 15 min = 8 mm/h
        (await SeriesAsync(id, toMinutes: 45)).RateMmPerHour.ShouldBe(8m);
        // até 60 min: janela 45–60 sem relatos novos → 0
        (await SeriesAsync(id, toMinutes: 60)).RateMmPerHour.ShouldBe(0m);
    }

    [Fact]
    public async Task Primeiro_relato_da_historia_nao_conta_como_chuva()
    {
        var id = await NewGaugeAsync((1, 2500), (2, 2500));

        var rain = await SeriesAsync(id);

        rain.TotalTips.ShouldBe(0);
        rain.Points.Single().Reports.ShouldBe(2);
        rain.LastTipAt.ShouldBeNull();
    }

    [Fact]
    public async Task Calibracao_alterada_vale_para_todo_o_historico()
    {
        var id = await NewGaugeAsync((0, 10), (10, 30));
        var sensor = (await db.SendAsync(new GetSensorByIdQuery(id))).Value;

        var updated = await db.SendAsync(new UpdateSensorCommand(id, sensor.Name, sensor.Location, true, 0.2m));

        updated.Value.RainMmPerTip.ShouldBe(0.2m);
        (await SeriesAsync(id)).TotalMm.ShouldBe(4m);
    }

    [Fact]
    public async Task Calibracao_fora_da_faixa_e_rejeitada_na_validacao()
    {
        var id = await NewGaugeAsync((0, 1));

        var result = await db.SendAsync(new UpdateSensorCommand(id, "PLUVIOMETRO - X", null, true, 50m));

        result.IsFailure.ShouldBeTrue();
        (await db.ScalarAsync<decimal?>("""SELECT "RainMmPerTip" FROM "Sensors" WHERE "Id" = @id""", ("id", id))).ShouldBeNull();
    }

    [Fact]
    public async Task Sensor_que_nao_e_pluviometro_e_rejeitado()
    {
        var sensors = (await db.SendAsync(new GetSensorsQuery())).Value;
        var id = Guid.CreateVersion7();
        await db.ScalarAsync<object>("""
            INSERT INTO "Sensors" ("Id", "Name", "Model", "IsActive", "CreatedAt") VALUES (@id, @name, 'BME280', TRUE, now())
            """, ("id", id), ("name", $"BME280 - NAOCHOVE{sensors.Count}{Random.Shared.Next(1_000_000)}"));

        var result = await db.SendAsync(new GetRainSeriesQuery(id, T0, T0.AddHours(1), 900));

        result.Error.Code.ShouldBe("Sensor.NotRainGauge");
    }
}
