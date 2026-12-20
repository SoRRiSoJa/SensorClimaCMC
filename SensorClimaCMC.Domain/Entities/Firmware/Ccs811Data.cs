using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Entities.Firmware;

/// <summary>
/// Espelho da struct C <c>CCS811Data</c> (eCO2, eTVOC, available).
/// O firmware compensa o CCS811 com temperatura/umidade do HDC1080.
/// </summary>
public sealed class Ccs811Data
{
    /// <summary>CO2 equivalente (ppm).</summary>
    public decimal? ECO2 { get; init; }
    /// <summary>Compostos orgânicos voláteis totais (ppb).</summary>
    public decimal? ETVOC { get; init; }
    public bool Available { get; init; }
    public DateTime? ReadAt { get; init; }

    public static Ccs811Data FromReadings(IEnumerable<Reading> readings)
    {
        var latest = FirmwareSnapshot.LatestByType(readings);
        return new Ccs811Data
        {
            ECO2 = FirmwareSnapshot.ValueOf(latest, SensorReadingType.ECO2),
            ETVOC = FirmwareSnapshot.ValueOf(latest, SensorReadingType.ETVOC),
            Available = latest.Count > 0,
            ReadAt = FirmwareSnapshot.LastAt(latest)
        };
    }
}
