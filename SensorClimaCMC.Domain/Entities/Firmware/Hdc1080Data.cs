using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Entities.Firmware;

/// <summary>Espelho da struct C <c>HDC1080Data</c> (temperature, humidity, available).</summary>
public sealed class Hdc1080Data
{
    public decimal? Temperature { get; init; }
    public decimal? Humidity { get; init; }
    public bool Available { get; init; }
    public DateTime? ReadAt { get; init; }

    public static Hdc1080Data FromReadings(IEnumerable<Reading> readings)
    {
        var latest = FirmwareSnapshot.LatestByType(readings);
        return new Hdc1080Data
        {
            Temperature = FirmwareSnapshot.ValueOf(latest, SensorReadingType.Temperature),
            Humidity = FirmwareSnapshot.ValueOf(latest, SensorReadingType.Humidity),
            Available = latest.Count > 0,
            ReadAt = FirmwareSnapshot.LastAt(latest)
        };
    }
}
