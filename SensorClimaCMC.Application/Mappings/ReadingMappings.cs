using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Contracts.Readings;
using SensorClimaCMC.Contracts.Realtime;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Entities;

namespace SensorClimaCMC.Application.Mappings;

public static class ReadingMappings
{
    public static ReadingDto ToDto(this ReadingRow row) => new(
        row.Id, row.SensorId, row.Description, row.Type, row.TypeName, row.Unit, row.Value, row.RawValue, row.RegisterDate);

    public static LatestReadingDto ToDto(this LatestReadingRow row) => new(
        row.SensorId, row.SensorName, row.SensorModel, row.SensorLocation, row.Type, row.TypeName, row.Unit, row.Value, row.RegisterDate);

    public static ReadingTypeDto ToDto(this ReadingTypeInfo info) => new(
        info.Id, info.Code, info.Name, info.Unit, info.Decimals, info.ScaleMin, info.ScaleMax, info.WarningLow, info.WarningHigh);

    public static SeriesPointDto ToDto(this SeriesPointRow row) => new(row.Bucket, row.Avg, row.Min, row.Max, row.Count);

    public static ReadingRegisteredEvent ToRegisteredEvent(this Reading reading, Sensor sensor) => new(
        reading.Id,
        sensor.Id,
        sensor.Name,
        sensor.Model.ToString(),
        sensor.Location,
        (int)reading.Type,
        reading.Type.Unit(),
        reading.Value,
        reading.RegisterDate);
}
