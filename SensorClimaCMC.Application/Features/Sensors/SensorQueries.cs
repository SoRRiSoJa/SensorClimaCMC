using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Mappings;
using SensorClimaCMC.Contracts.Sensors;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Entities.Firmware;
using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Application.Features.Sensors;

// ---------- GetSensors ----------
public sealed record GetSensorsQuery(bool ActiveOnly = false) : IQuery<IReadOnlyList<SensorDto>>;

internal sealed class GetSensorsQueryHandler(ISensorRepository sensors) : IQueryHandler<GetSensorsQuery, IReadOnlyList<SensorDto>>
{
    public async Task<Result<IReadOnlyList<SensorDto>>> Handle(GetSensorsQuery request, CancellationToken ct)
    {
        var list = await sensors.ListAsync(request.ActiveOnly, ct);
        return list.Select(s => s.ToDto()).ToList();
    }
}

// ---------- GetSensorById ----------
public sealed record GetSensorByIdQuery(Guid Id) : IQuery<SensorDto>;

internal sealed class GetSensorByIdQueryHandler(ISensorRepository sensors) : IQueryHandler<GetSensorByIdQuery, SensorDto>
{
    public async Task<Result<SensorDto>> Handle(GetSensorByIdQuery request, CancellationToken ct)
    {
        var sensor = await sensors.GetByIdAsync(request.Id, ct);
        return sensor is null ? DomainErrors.Sensor.NotFound(request.Id) : sensor.ToDto();
    }
}

// ---------- GetSensorSnapshot (structs do firmware) ----------
public sealed record GetSensorSnapshotQuery(Guid Id) : IQuery<SensorSnapshotDto>;

internal sealed class GetSensorSnapshotQueryHandler(ISensorRepository sensors, IReadingRepository readings)
    : IQueryHandler<GetSensorSnapshotQuery, SensorSnapshotDto>
{
    public async Task<Result<SensorSnapshotDto>> Handle(GetSensorSnapshotQuery request, CancellationToken ct)
    {
        var sensor = await sensors.GetByIdAsync(request.Id, ct);
        if (sensor is null) return DomainErrors.Sensor.NotFound(request.Id);

        var latest = await readings.GetLatestBySensorAsync(sensor.Id, ct);

        return new SensorSnapshotDto(
            sensor.Id,
            sensor.Name,
            sensor.Model.ToString(),
            sensor.Model == SensorModel.BME280 ? Bme280Data.FromReadings(latest).ToDto() : null,
            sensor.Model == SensorModel.HDC1080 ? Hdc1080Data.FromReadings(latest).ToDto() : null,
            sensor.Model == SensorModel.CCS811 ? Ccs811Data.FromReadings(latest).ToDto() : null,
            sensor.EffectiveRainMmPerTip is { } mm ? RainGaugeData.FromReadings(latest, mm).ToDto() : null);
    }
}
