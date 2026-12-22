using SensorClimaCMC.Application.Features.Weather;

namespace SensorClimaCMC.Tests.Integration;

/// <summary>Fusão dos sensores da aba Tempo com as médias por intervalo calculadas no PostgreSQL.</summary>
public class WeatherIntegrationTests(PostgresFixture db)
{
    private static readonly DateTime T0 = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private async Task<Guid> SensorAsync(string model, string location, bool active = true)
    {
        var id = Guid.CreateVersion7();
        await db.ScalarAsync<object>("""
            INSERT INTO "Sensors" ("Id", "Name", "Model", "Location", "IsActive", "CreatedAt")
            VALUES (@id, @name, @model, @location, @active, now())
            """, ("id", id), ("name", $"{model} - {location}"), ("model", model), ("location", location), ("active", active));
        return id;
    }

    private Task ReadingAsync(Guid sensor, int type, decimal value, DateTime at) =>
        db.ScalarAsync<object>("""
            INSERT INTO "Readings" ("Id", "SensorId", "Description", "Type", "Value", "RegisterDate")
            VALUES (uuidv7(), @id, 'x', @type, @value, @at)
            """, ("id", sensor), ("type", type), ("value", value), ("at", at));

    [Fact]
    public async Task Serie_combinada_pondera_pela_exatidao_descarta_discrepante_e_ignora_inativos()
    {
        var location = $"WX{Random.Shared.Next(1_000_000)}";
        var bme = await SensorAsync("BME280", location);
        var hdc = await SensorAsync("HDC1080", location);
        var broken = await SensorAsync("HDC1080", location + "B");
        var inactive = await SensorAsync("BME280", location + "I", active: false);
        await db.ScalarAsync<object>("""UPDATE "Sensors" SET "Location" = @l WHERE "Id" = ANY(@ids)""",
            ("l", location), ("ids", new[] { broken, inactive }));

        foreach (var m in new[] { 1, 4 }) // duas leituras no mesmo intervalo de 10 min → média
        {
            await ReadingAsync(bme, 1, m == 1 ? 19.9m : 20.1m, T0.AddMinutes(m));
            await ReadingAsync(hdc, 1, 21m, T0.AddMinutes(m));
            await ReadingAsync(broken, 1, 45m, T0.AddMinutes(m));
            await ReadingAsync(inactive, 1, -10m, T0.AddMinutes(m));
        }

        var result = await db.SendAsync(new GetWeatherSeriesQuery("temperature", T0, T0.AddMinutes(30), 600, location));

        var point = result.Value.ShouldHaveSingleItem().Points.ShouldHaveSingleItem();
        point.Bucket.ShouldBe(T0);
        point.Sensors.ShouldBe(3);           // o inativo nem entra
        point.Value.ShouldBe(20.86m);        // BME 20,0 (média) e HDC 21 ponderados; 45 descartado
    }

    [Fact]
    public async Task Agora_usa_so_leituras_recentes_do_local_e_calcula_derivadas()
    {
        var location = $"WX{Random.Shared.Next(1_000_000)}";
        var bme = await SensorAsync("BME280", location);
        var now = DateTime.UtcNow;
        await ReadingAsync(bme, 1, 25m, now.AddSeconds(-5));
        await ReadingAsync(bme, 2, 60m, now.AddSeconds(-5));
        await ReadingAsync(bme, 3, 925m, now.AddSeconds(-5));

        var result = await db.SendAsync(new GetWeatherNowQuery(location));

        var now2 = result.Value;
        now2.Temperature!.Value.ShouldBe(25m);
        now2.Temperature.Sensors.ShouldHaveSingleItem().Weight.ShouldBe(1);
        now2.Humidity!.Value.ShouldBe(60m);
        now2.DewPoint!.Value.ShouldBe(16.7m, 0.1m);
        now2.ECO2.ShouldBeNull();
        now2.SeaLevelPressure.ShouldBeNull(); // sem altitude (previsão substituída nos testes)
        now2.PressureTrend3h.ShouldBeNull();  // sem 3 h de histórico
    }
}
