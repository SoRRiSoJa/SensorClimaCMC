using SensorClimaCMC.Contracts.Sensors;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Entities.Firmware;

namespace SensorClimaCMC.Application.Mappings;

/// <summary>Mapeamento manual Entity → DTO (sem AutoMapper).</summary>
public static class SensorMappings
{
    public static SensorDto ToDto(this Sensor sensor) => new(
        sensor.Id,
        sensor.Name,
        sensor.Model.ToString(),
        sensor.Location,
        sensor.DeviceId,
        sensor.IsActive,
        sensor.CreatedAt,
        sensor.UpdatedAt,
        sensor.LastReadingAt,
        sensor.EffectiveRainMmPerTip);

    public static Bme280DataDto ToDto(this Bme280Data d) => new(d.Temperature, d.Humidity, d.Pressure, d.Altitude, d.Available, d.ReadAt);

    public static Hdc1080DataDto ToDto(this Hdc1080Data d) => new(d.Temperature, d.Humidity, d.Available, d.ReadAt);

    public static RainGaugeDataDto ToDto(this RainGaugeData d) => new(d.TotalTips, d.MmPerTip, d.Available, d.ReadAt);

    public static Ccs811DataDto ToDto(this Ccs811Data d) => new(d.ECO2, d.ETVOC, d.Available, d.ReadAt);
}
