using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Refit;
using SensorClimaCMC.Application.Abstractions.External;
using SensorClimaCMC.Application.Options;

namespace SensorClimaCMC.Infrastructure.External.OpenMeteo;

/// <summary>
/// Previsão via Open-Meteo com cache: cópia "fresca" por <see cref="WeatherOptions.ForecastCacheMinutes"/> e
/// cópia de reserva por 6 h, servida (marcada como Stale) quando a fonte falha.
/// </summary>
internal sealed class OpenMeteoForecastProvider(
    IOpenMeteoApi api,
    IMemoryCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider clock,
    ILogger<OpenMeteoForecastProvider> logger) : IWeatherForecastProvider
{
    private const string FreshKey = "weather:forecast:fresh";
    private const string BackupKey = "weather:forecast:backup";
    private const string CurrentFields = "temperature_2m,relative_humidity_2m,weather_code,cloud_cover,is_day,pressure_msl,precipitation";
    private const string DailyFields = "weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,precipitation_sum";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<ForecastData?> GetForecastAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(FreshKey, out ForecastData? fresh)) return fresh;

        await Gate.WaitAsync(ct); // uma única chamada externa por vez (vários circuitos/abas ao mesmo tempo)
        try
        {
            if (cache.TryGetValue(FreshKey, out fresh)) return fresh;
            var o = options.Value;
            var response = await api.GetForecastAsync(
                o.Latitude.ToString(CultureInfo.InvariantCulture), o.Longitude.ToString(CultureInfo.InvariantCulture),
                CurrentFields, DailyFields, "auto", o.ForecastDays, ct);

            var data = Map(response, clock.GetUtcNow().UtcDateTime);
            cache.Set(FreshKey, data, TimeSpan.FromMinutes(o.ForecastCacheMinutes));
            cache.Set(BackupKey, data, TimeSpan.FromHours(6));
            return data;
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                       && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Open-Meteo indisponível");
            return cache.TryGetValue(BackupKey, out ForecastData? backup) && backup is not null ? backup with { Stale = true } : null;
        }
        finally
        {
            Gate.Release();
        }
    }

    internal static ForecastData Map(OpenMeteoResponse r, DateTime fetchedAt)
    {
        var offset = TimeSpan.FromSeconds(r.UtcOffsetSeconds);
        var c = r.Current;
        var observed = c is not null && DateTime.TryParse(c.Time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? DateTime.SpecifyKind(local - offset, DateTimeKind.Utc)
            : fetchedAt;

        var daily = new List<ForecastDay>();
        if (r.Daily is { } d)
        {
            for (var i = 0; i < d.Time.Count; i++)
            {
                if (!DateOnly.TryParse(d.Time[i], CultureInfo.InvariantCulture, out var date)) continue;
                daily.Add(new ForecastDay(date, At(d.WeatherCode, i) ?? 0, At(d.TemperatureMax, i), At(d.TemperatureMin, i),
                    At(d.PrecipitationProbability, i), At(d.PrecipitationSum, i)));
            }
        }

        return new ForecastData(r.Latitude, r.Longitude, r.Elevation, fetchedAt, Stale: false,
            new ForecastCurrent(observed, c?.WeatherCode ?? 0, (c?.IsDay ?? 1) == 1, c?.CloudCover, c?.Temperature, c?.Humidity,
                c?.PressureMsl, c?.Precipitation),
            daily);
    }

    private static T? At<T>(IReadOnlyList<T?>? list, int i) where T : struct => list is not null && i < list.Count ? list[i] : null;
}
