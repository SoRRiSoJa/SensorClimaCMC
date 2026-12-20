using SensorClimaCMC.Contracts.Readings;
using SensorClimaCMC.Contracts.Systems;

namespace SensorClimaCMC.Contracts.Dashboard;

public sealed record DashboardDto(
    DateTime GeneratedAt,
    IReadOnlyList<DashboardSensorDto> Sensors,
    IReadOnlyList<ReadingTypeDto> ReadingTypes,
    MessagingStatsDto Messaging);

public sealed record DashboardSensorDto(
    Guid Id,
    string Name,
    string Model,
    string? Location,
    bool IsActive,
    DateTime? LastReadingAt,
    IReadOnlyList<DashboardValueDto> Values);

public sealed record DashboardValueDto(int Type, string TypeName, string Unit, decimal Value, DateTime RegisterDate);
