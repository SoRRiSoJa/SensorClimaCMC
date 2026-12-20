using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Entities.Firmware;

/// <summary>
/// Espelho da struct C <c>BME280Data</c> (temperature, humidity, pressure, altitude, available).
/// Montado a partir das últimas leituras persistidas de um sensor BME280.
/// </summary>
public sealed class Bme280Data
{
    public decimal? Temperature { get; init; }
    public decimal? Humidity { get; init; }
    /// <summary>Em hPa (normalizado; o firmware envia Pa).</summary>
    public decimal? Pressure { get; init; }
    public decimal? Altitude { get; init; }
    public bool Available { get; init; }
    public DateTime? ReadAt { get; init; }

    public static Bme280Data FromReadings(IEnumerable<Reading> readings)
    {
        var latest = FirmwareSnapshot.LatestByType(readings);
        return new Bme280Data
        {
            Temperature = FirmwareSnapshot.ValueOf(latest, SensorReadingType.Temperature),
            Humidity = FirmwareSnapshot.ValueOf(latest, SensorReadingType.Humidity),
            Pressure = FirmwareSnapshot.ValueOf(latest, SensorReadingType.Pressure),
            Altitude = FirmwareSnapshot.ValueOf(latest, SensorReadingType.Altitude),
            Available = latest.Count > 0,
            ReadAt = FirmwareSnapshot.LastAt(latest)
        };
    }
}
