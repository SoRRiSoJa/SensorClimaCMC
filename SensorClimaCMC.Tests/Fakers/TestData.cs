using System.Globalization;
using Bogus;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Tests.Fakers;

/// <summary>Massa de dados com Bogus, imitando o que o firmware RemoteSensor publica.</summary>
public static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);

    private static readonly string[] Locations = ["ESCRITORIO", "SALA", "QUARTO", "VARANDA", "LABORATORIO"];

    public static string SensorName(SensorModel model, Faker? f = null) =>
        $"{model} - {(f ?? new Faker()).PickRandom(Locations)}";

    /// <summary>Valor plausível por tipo (pressão em Pa, como o firmware envia).</summary>
    public static decimal PlausibleRaw(SensorReadingType type, Faker f) => type switch
    {
        SensorReadingType.Temperature => Math.Round(f.Random.Decimal(15, 35), 2),
        SensorReadingType.Humidity => Math.Round(f.Random.Decimal(30, 80), 2),
        SensorReadingType.Pressure => Math.Round(f.Random.Decimal(98_000, 103_000), 2),
        SensorReadingType.Altitude => Math.Round(f.Random.Decimal(0, 900), 2),
        SensorReadingType.ECO2 => Math.Round(f.Random.Decimal(400, 1500), 2),
        SensorReadingType.ETVOC => Math.Round(f.Random.Decimal(0, 400), 2),
        _ => 0
    };

    public static readonly Faker<FirmwareMessage> Messages = new Faker<FirmwareMessage>("pt_BR")
        .CustomInstantiator(f =>
        {
            var model = f.PickRandom(SensorModel.BME280, SensorModel.HDC1080, SensorModel.CCS811);
            var type = model switch
            {
                SensorModel.BME280 => f.PickRandom(SensorReadingType.Temperature, SensorReadingType.Humidity, SensorReadingType.Pressure, SensorReadingType.Altitude),
                SensorModel.HDC1080 => f.PickRandom(SensorReadingType.Temperature, SensorReadingType.Humidity),
                _ => f.PickRandom(SensorReadingType.ECO2, SensorReadingType.ETVOC)
            };
            return new FirmwareMessage(SensorName(model, f), type, PlausibleRaw(type, f));
        });

    public static Sensor NewSensor(SensorModel model = SensorModel.BME280, string? location = null) =>
        Sensor.Create($"{model} - {location ?? "ESCRITORIO"}", Now).Value;
}

/// <summary>Mensagem como sai do ESP32: tópico sensors/readings/{type} + JSON.</summary>
public sealed record FirmwareMessage(string Description, SensorReadingType Type, decimal Value)
{
    public string Topic => $"sensors/readings/{(int)Type}";
    public string RoutingKey => $"sensors.readings.{(int)Type}";

    public string Json =>
        $"{{\"Description\":\"{Description}\",\"Type\":{(int)Type},\"Value\":{Value.ToString("0.00", CultureInfo.InvariantCulture)}}}";
}
