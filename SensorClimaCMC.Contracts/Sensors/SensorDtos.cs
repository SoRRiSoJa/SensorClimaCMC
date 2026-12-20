namespace SensorClimaCMC.Contracts.Sensors;

public sealed record SensorDto(
    Guid Id,
    string Name,
    string Model,
    string? Location,
    string? DeviceId,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    DateTime? LastReadingAt);

public sealed record CreateSensorRequest(string Name, string? Location, string? Model, string? DeviceId);

public sealed record UpdateSensorRequest(string Name, string? Location, bool IsActive);

/// <summary>Última leitura no formato das structs do firmware. Apenas um dos blocos é preenchido, conforme o modelo.</summary>
public sealed record SensorSnapshotDto(
    Guid SensorId,
    string SensorName,
    string Model,
    Bme280DataDto? Bme280,
    Hdc1080DataDto? Hdc1080,
    Ccs811DataDto? Ccs811);

public sealed record Bme280DataDto(decimal? Temperature, decimal? Humidity, decimal? Pressure, decimal? Altitude, bool Available, DateTime? ReadAt);

public sealed record Hdc1080DataDto(decimal? Temperature, decimal? Humidity, bool Available, DateTime? ReadAt);

public sealed record Ccs811DataDto(decimal? ECO2, decimal? ETVOC, bool Available, DateTime? ReadAt);
