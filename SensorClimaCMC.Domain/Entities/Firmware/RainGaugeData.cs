using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Entities.Firmware;

/// <summary>
/// Espelho da struct C <c>RainGaugeData</c> do firmware (contador de basculadas persistido em NVS):
/// <code>
/// typedef struct {
///   uint32_t totalTips;   // basculadas desde a instalação
///   uint32_t rejected;    // pulsos descartados pelo debounce (diagnóstico, só na Serial)
///   bool available;
/// } RainGaugeData;
/// </code>
/// </summary>
public sealed class RainGaugeData
{
    /// <summary>Total acumulado de basculadas (último valor publicado).</summary>
    public decimal? TotalTips { get; init; }
    /// <summary>Calibração aplicada pela central (mm por basculada).</summary>
    public decimal MmPerTip { get; init; }
    public bool Available { get; init; }
    public DateTime? ReadAt { get; init; }

    public static RainGaugeData FromReadings(IEnumerable<Reading> readings, decimal mmPerTip)
    {
        var latest = FirmwareSnapshot.LatestByType(readings);
        return new RainGaugeData
        {
            TotalTips = FirmwareSnapshot.ValueOf(latest, SensorReadingType.RainTips),
            MmPerTip = mmPerTip,
            Available = latest.ContainsKey(SensorReadingType.RainTips),
            ReadAt = FirmwareSnapshot.LastAt(latest)
        };
    }
}
