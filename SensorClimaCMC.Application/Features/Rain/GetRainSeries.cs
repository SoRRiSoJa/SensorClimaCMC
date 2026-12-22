using FluentValidation;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Contracts.Rain;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Application.Features.Rain;

/// <summary>
/// Chuva (mm) por intervalo de um pluviômetro, calculada a partir do contador acumulado de basculadas.
/// <paramref name="Origin"/> alinha os intervalos (ex.: meia-noite local para totais diários); padrão 2000-01-01 UTC.
/// </summary>
public sealed record GetRainSeriesQuery(Guid SensorId, DateTime? From, DateTime? To, int? BucketSeconds, DateTime? Origin = null)
    : IQuery<RainSeriesDto>;

internal sealed class GetRainSeriesQueryValidator : AbstractValidator<GetRainSeriesQuery>
{
    public GetRainSeriesQueryValidator()
    {
        RuleFor(x => x.SensorId).NotEmpty();
        RuleFor(x => x.BucketSeconds).InclusiveBetween(60, 86_400).When(x => x.BucketSeconds.HasValue);
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From < x.To).WithMessage("'From' deve ser anterior a 'To'.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || (x.To.Value - x.From.Value).TotalDays <= 366)
            .WithMessage("O intervalo máximo é de 366 dias.");
    }
}

internal sealed class GetRainSeriesQueryHandler(ISensorRepository sensors, IReadingRepository readings, TimeProvider clock)
    : IQueryHandler<GetRainSeriesQuery, RainSeriesDto>
{
    /// <summary>Janela da intensidade "agora" (mm/h extrapolado).</summary>
    internal static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(15);

    private static readonly DateTime DefaultOrigin = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public async Task<Result<RainSeriesDto>> Handle(GetRainSeriesQuery q, CancellationToken ct)
    {
        var sensor = await sensors.GetByIdAsync(q.SensorId, ct);
        if (sensor is null) return DomainErrors.Sensor.NotFound(q.SensorId);
        if (sensor.EffectiveRainMmPerTip is not { } mmPerTip) return DomainErrors.Sensor.NotRainGauge(q.SensorId);

        var to = q.To?.ToUniversalTime() ?? clock.GetUtcNow().UtcDateTime;
        var from = q.From?.ToUniversalTime() ?? to.AddHours(-24);
        var bucket = q.BucketSeconds ?? AutoBucket(from, to);
        var origin = q.Origin?.ToUniversalTime() ?? DefaultOrigin;

        var rows = await readings.GetRainSeriesAsync(q.SensorId, from, to, bucket, origin, ct);
        var recentFrom = to - RateWindow;
        var recent = await readings.GetRainSeriesAsync(q.SensorId, recentFrom, to, (int)RateWindow.TotalSeconds, recentFrom, ct);

        var totalTips = rows.Sum(r => r.Tips);
        var recentMm = recent.Sum(r => r.Tips) * mmPerTip;
        return new RainSeriesDto(
            q.SensorId, from, to, bucket, mmPerTip,
            TotalMm: totalTips * mmPerTip,
            TotalTips: totalTips,
            RateMmPerHour: Math.Round(recentMm * (decimal)(TimeSpan.FromHours(1) / RateWindow), 2),
            LastTipAt: rows.Max(r => r.LastTipAt),
            LastReportAt: rows.Count == 0 ? null : rows.Max(r => r.LastReportAt),
            Points: rows.Select(r => new RainPointDto(r.Bucket, r.Tips * mmPerTip, r.Tips, r.Reports)).ToList());
    }

    /// <summary>Intervalos "redondos" (5 min, 15 min, 1 h, 1 dia) com ~24–96 barras.</summary>
    internal static int AutoBucket(DateTime from, DateTime to) => (to - from).TotalHours switch
    {
        <= 2 => 300,
        <= 12 => 900,
        <= 72 => 3600,
        _ => 86_400
    };
}
