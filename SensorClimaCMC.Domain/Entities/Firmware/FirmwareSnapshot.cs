using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Entities.Firmware;

internal static class FirmwareSnapshot
{
    public static IReadOnlyDictionary<SensorReadingType, Reading> LatestByType(IEnumerable<Reading> readings) =>
        readings
            .GroupBy(r => r.Type)
            .ToDictionary(g => g.Key, g => g.MaxBy(r => r.RegisterDate)!);

    public static decimal? ValueOf(IReadOnlyDictionary<SensorReadingType, Reading> latest, SensorReadingType type) =>
        latest.TryGetValue(type, out var r) ? r.Value : null;

    public static DateTime? LastAt(IReadOnlyDictionary<SensorReadingType, Reading> latest) =>
        latest.Count == 0 ? null : latest.Values.Max(r => r.RegisterDate);
}
