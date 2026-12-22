using FluentValidation;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Application.Abstractions.External;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Options;
using SensorClimaCMC.Contracts.Weather;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Services;

namespace SensorClimaCMC.Application.Features.Weather;

// ---------- GetWeatherNow: condições atuais da estação (sensores combinados) ----------
public sealed record GetWeatherNowQuery(string? Location = null) : IQuery<WeatherNowDto>;

internal sealed class GetWeatherNowQueryHandler(
    IReadingRepository readings,
    IWeatherForecastProvider forecast,
    IOptions<WeatherOptions> options,
    TimeProvider clock) : IQueryHandler<GetWeatherNowQuery, WeatherNowDto>
{
    public async Task<Result<WeatherNowDto>> Handle(GetWeatherNowQuery q, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var since = now.AddMinutes(-options.Value.StaleAfterMinutes);
        var latest = (await readings.GetLatestAsync(null, activeOnly: true, ct))
            .Where(r => r.RegisterDate >= since)
            .Where(r => q.Location is null || string.Equals(r.SensorLocation, q.Location, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var readAt = latest.GroupBy(r => r.SensorId).ToDictionary(g => g.Key, g => g.Max(r => r.RegisterDate));

        var fused = new Dictionary<SensorReadingType, FusionResult>();
        foreach (var type in WeatherFusion.FusedTypes)
        {
            var inputs = latest.Where(r => r.Type == (int)type)
                .Select(r => new FusionInput(r.SensorId, r.SensorName, WeatherFusion.ParseModel(r.SensorModel), r.Value)).ToList();
            if (SensorFusion.Combine(type, inputs) is { } result) fused[type] = result;
        }

        var values = fused.ToDictionary(kv => kv.Key, kv => kv.Value.Value);
        var elevation = await StationElevation.ResolveAsync(options.Value, forecast, ct);
        var trend = await PressureTrendAsync(now, q.Location, ct);

        FusedValueDto? Dto(SensorReadingType t) => fused.TryGetValue(t, out var r) ? r.ToDto(t, readAt) : null;
        return new WeatherNowDto(
            now, q.Location,
            Dto(SensorReadingType.Temperature), Dto(SensorReadingType.Humidity), Dto(SensorReadingType.Pressure),
            Dto(SensorReadingType.ECO2), Dto(SensorReadingType.ETVOC),
            WeatherFusion.Compute(WeatherQuantity.DewPoint, values, elevation),
            WeatherFusion.Compute(WeatherQuantity.HeatIndex, values, elevation),
            WeatherFusion.Compute(WeatherQuantity.AbsoluteHumidity, values, elevation),
            WeatherFusion.Compute(WeatherQuantity.SeaLevelPressure, values, elevation),
            trend, elevation,
            latest.Count == 0 ? null : latest.Max(r => r.RegisterDate));
    }

    /// <summary>Tendência barométrica (convenção sinótica: variação em 3 h), com a pressão combinada a cada 10 min.</summary>
    private async Task<decimal?> PressureTrendAsync(DateTime now, string? location, CancellationToken ct)
    {
        var rows = await readings.GetBucketsBySensorAsync([(int)SensorReadingType.Pressure], now.AddHours(-3), now, 600, location, ct);
        var series = rows.GroupBy(r => r.Bucket).OrderBy(g => g.Key)
            .Select(g => (Bucket: g.Key, Value: SensorFusion.Combine(SensorReadingType.Pressure, g.Select(WeatherFusion.ToInput).ToList())!.Value))
            .ToList();
        // Exige histórico cobrindo quase as 3 h (primeiro intervalo nos primeiros 30 min)
        if (series.Count < 2 || series[0].Bucket > now.AddHours(-2.5)) return null;
        return Math.Round(series[^1].Value - series[0].Value, 2);
    }
}

// ---------- GetWeatherSeries: séries combinadas (várias grandezas numa chamada) ----------
public sealed record GetWeatherSeriesQuery(string Quantities, DateTime? From, DateTime? To, int? BucketSeconds, string? Location = null)
    : IQuery<IReadOnlyList<WeatherSeriesDto>>;

internal sealed class GetWeatherSeriesQueryValidator : AbstractValidator<GetWeatherSeriesQuery>
{
    public GetWeatherSeriesQueryValidator()
    {
        RuleFor(x => x.Quantities).NotEmpty()
            .Must(q => q.Split(',', StringSplitOptions.RemoveEmptyEntries).All(p => WeatherFusion.TryParse(p, out _)))
            .WithMessage($"Grandezas aceitas: {string.Join(", ", Enum.GetValues<WeatherQuantity>().Select(WeatherFusion.Code))}.");
        RuleFor(x => x.BucketSeconds).InclusiveBetween(60, 86_400).When(x => x.BucketSeconds.HasValue);
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From < x.To).WithMessage("'From' deve ser anterior a 'To'.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || (x.To.Value - x.From.Value).TotalDays <= 31)
            .WithMessage("O intervalo máximo é de 31 dias.");
    }
}

internal sealed class GetWeatherSeriesQueryHandler(
    IReadingRepository readings,
    IWeatherForecastProvider forecast,
    IOptions<WeatherOptions> options,
    TimeProvider clock) : IQueryHandler<GetWeatherSeriesQuery, IReadOnlyList<WeatherSeriesDto>>
{
    /// <summary>Pontos alvo quando o intervalo não é informado.</summary>
    internal const int TargetPoints = 144;

    public async Task<Result<IReadOnlyList<WeatherSeriesDto>>> Handle(GetWeatherSeriesQuery q, CancellationToken ct)
    {
        var to = q.To?.ToUniversalTime() ?? clock.GetUtcNow().UtcDateTime;
        var from = q.From?.ToUniversalTime() ?? to.AddHours(-24);
        var bucket = q.BucketSeconds ?? Math.Max(60, (int)Math.Ceiling((to - from).TotalSeconds / TargetPoints / 60) * 60);
        var quantities = q.Quantities.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => WeatherFusion.TryParse(p, out var w) ? w : throw new InvalidOperationException()).Distinct().ToList();

        var types = quantities.SelectMany(WeatherFusion.Inputs).Distinct().ToList();
        var rows = await readings.GetBucketsBySensorAsync(types.Select(t => (int)t).ToList(), from, to, bucket, q.Location, ct);
        double? elevation = quantities.Contains(WeatherQuantity.SeaLevelPressure)
            ? await StationElevation.ResolveAsync(options.Value, forecast, ct)
            : null;

        // Fusão por intervalo e tipo
        var perBucket = rows.GroupBy(r => r.Bucket).OrderBy(g => g.Key).Select(g =>
        {
            var fused = g.GroupBy(r => (SensorReadingType)r.Type).ToDictionary(
                t => t.Key,
                t => SensorFusion.Combine(t.Key, t.Select(WeatherFusion.ToInput).ToList())!.Value);
            return (Bucket: g.Key, Fused: fused, Sensors: g.Select(r => r.SensorId).Distinct().Count());
        }).ToList();

        IReadOnlyList<WeatherSeriesDto> series = quantities.Select(quantity => new WeatherSeriesDto(
            WeatherFusion.Code(quantity), WeatherFusion.Unit(quantity), from, to, bucket, q.Location,
            perBucket
                .Select(b => (b.Bucket, Value: WeatherFusion.Compute(quantity, b.Fused, elevation), b.Sensors))
                .Where(b => b.Value is not null)
                .Select(b => new WeatherPointDto(b.Bucket, b.Value!.Value, b.Sensors))
                .ToList())).ToList();
        return Result.Success(series);
    }
}

// ---------- GetWeatherForecast: previsão regional (Open-Meteo) ----------
public sealed record GetWeatherForecastQuery : IQuery<WeatherForecastDto>;

internal sealed class GetWeatherForecastQueryHandler(IWeatherForecastProvider forecast, IOptions<WeatherOptions> options)
    : IQueryHandler<GetWeatherForecastQuery, WeatherForecastDto>
{
    public async Task<Result<WeatherForecastDto>> Handle(GetWeatherForecastQuery request, CancellationToken ct)
    {
        if (await forecast.GetForecastAsync(ct) is not { } f) return DomainErrors.Weather.ForecastUnavailable;

        var (condition, icon) = WmoWeatherCode.Describe(f.Current.WeatherCode, f.Current.IsDay);
        return new WeatherForecastDto(
            options.Value.LocationName, f.Latitude, f.Longitude, f.Elevation, "Open-Meteo", f.FetchedAtUtc, f.Stale,
            new CurrentConditionsDto(f.Current.ObservedAtUtc, f.Current.WeatherCode, condition, icon, f.Current.IsDay, f.Current.CloudCover,
                f.Current.Temperature, f.Current.Humidity, f.Current.PressureMsl, f.Current.Precipitation),
            f.Daily.Select(d =>
            {
                var (text, dayIcon) = WmoWeatherCode.Describe(d.WeatherCode);
                return new DailyForecastDto(d.Date, d.WeatherCode, text, dayIcon, d.TemperatureMax, d.TemperatureMin,
                    d.PrecipitationProbability, d.PrecipitationSum);
            }).ToList());
    }
}

// ---------- GetWeatherMap: camadas do mapa e quadros de satélite ----------
public sealed record GetWeatherMapQuery : IQuery<WeatherMapDto>;

internal sealed class GetWeatherMapQueryHandler(ISatelliteImageryProvider satellite, IOptions<WeatherOptions> options, TimeProvider clock)
    : IQueryHandler<GetWeatherMapQuery, WeatherMapDto>
{
    private const string GibsAttribution = "<a href=\"https://www.earthdata.nasa.gov/gibs\">NASA GIBS</a>";

    public async Task<Result<WeatherMapDto>> Handle(GetWeatherMapQuery request, CancellationToken ct)
    {
        var o = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        // Falha do GIBS não derruba o mapa: sem quadros, o front usa a imagem mais recente (URL sem tempo)
        var frames = await satellite.GetFramesAsync(now.AddHours(-o.SatelliteHours), now, ct) ?? [];

        var gibs = o.GibsBaseUrl.TrimEnd('/');
        // Camadas estáticas do GIBS (sem tempo na URL). Tudo do mesmo provedor público, sem chave.
        MapLayerDto Static(string name, string layer, string matrixSet, string ext, int maxNative, string attribution) =>
            new(name, $"{gibs}/wmts/epsg3857/best/{layer}/default/{matrixSet}/{{z}}/{{y}}/{{x}}.{ext}", attribution, maxNative, 12);

        var satelliteLayer = new MapLayerDto(
            "Nuvens — GOES-East GeoColor",
            $"{gibs}/wmts/epsg3857/best/{o.SatelliteLayer}/default/{{time}}/{o.SatelliteTileMatrixSet}/{{z}}/{{y}}/{{x}}.png",
            $"{GibsAttribution} · NOAA GOES-East GeoColor",
            o.SatelliteMaxNativeZoom, 12);

        return new WeatherMapDto(
            o.Latitude, o.Longitude, o.MapZoom, o.LocationName,
            Static("Relevo (Blue Marble)", "BlueMarble_ShadedRelief_Bathymetry", "GoogleMapsCompatible_Level8", "jpeg", 8,
                GibsAttribution),
            Static("Luzes noturnas (Black Marble)", "VIIRS_Black_Marble", "GoogleMapsCompatible_Level8", "png", 8,
                GibsAttribution),
            [
                Static("Fronteiras e litoral", "Reference_Features", "GoogleMapsCompatible_Level9", "png", 9, "© OpenStreetMap"),
                Static("Nomes", "Reference_Labels", "GoogleMapsCompatible_Level9", "png", 9, "")
            ],
            satelliteLayer,
            $"{gibs}/wmts/epsg3857/best/{o.SatelliteLayer}/default/{o.SatelliteTileMatrixSet}/{{z}}/{{y}}/{{x}}.png",
            frames);
    }
}

/// <summary>Altitude da estação: configurada ou, se vazia, a do modelo do Open-Meteo (em cache).</summary>
internal static class StationElevation
{
    public static async Task<double?> ResolveAsync(WeatherOptions options, IWeatherForecastProvider forecast, CancellationToken ct) =>
        options.ElevationMeters ?? (await forecast.GetForecastAsync(ct))?.Elevation;
}
