using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Mappings;
using SensorClimaCMC.Contracts.Dashboard;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Application.Features.Dashboard;

/// <summary>Tudo que o painel precisa em uma única chamada.</summary>
public sealed record GetDashboardQuery : IQuery<DashboardDto>;

internal sealed class GetDashboardQueryHandler(
    ISensorRepository sensors,
    IReadingRepository readings,
    IReadingTypeRepository types,
    IMessagingStatsReader stats,
    TimeProvider clock) : IQueryHandler<GetDashboardQuery, DashboardDto>
{
    public async Task<Result<DashboardDto>> Handle(GetDashboardQuery request, CancellationToken ct)
    {
        // Sequencial: os repositórios compartilham a mesma conexão scoped
        var sensorList = await sensors.ListAsync(activeOnly: true, ct);
        var latest = await readings.GetLatestAsync(null, activeOnly: true, ct);
        var typeList = await types.GetAllAsync(ct);
        var messaging = await stats.GetStatsAsync(ct);

        var bySensor = latest.ToLookup(r => r.SensorId);
        var dashboardSensors = sensorList
            .OrderBy(s => s.Location).ThenBy(s => s.Model).ThenBy(s => s.Name)
            .Select(s => new DashboardSensorDto(
                s.Id, s.Name, s.Model.ToString(), s.Location, s.IsActive, s.LastReadingAt,
                bySensor[s.Id].OrderBy(r => r.Type)
                    .Select(r => new DashboardValueDto(r.Type, r.TypeName, r.Unit, r.Value, r.RegisterDate))
                    .ToList()))
            .ToList();

        return new DashboardDto(
            clock.GetUtcNow().UtcDateTime,
            dashboardSensors,
            typeList.Select(t => t.ToDto()).ToList(),
            messaging.ToDto());
    }
}
