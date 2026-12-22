using System.Text.Json.Serialization;
using Refit;

namespace SensorClimaCMC.Infrastructure.External.OpenMeteo;

/// <summary>
/// Open-Meteo Forecast API (https://open-meteo.com/en/docs) — pública, sem chave, licença CC BY 4.0.
/// Coordenadas vão como texto já formatado (InvariantCulture) para não depender da cultura do processo.
/// </summary>
public interface IOpenMeteoApi
{
    [Get("/v1/forecast")]
    Task<OpenMeteoResponse> GetForecastAsync(
        [AliasAs("latitude")] string latitude,
        [AliasAs("longitude")] string longitude,
        [AliasAs("current")] string current,
        [AliasAs("daily")] string daily,
        [AliasAs("timezone")] string timezone,
        [AliasAs("forecast_days")] int forecastDays,
        CancellationToken ct);
}

public sealed record OpenMeteoResponse(
    [property: JsonPropertyName("latitude")] double Latitude,
    [property: JsonPropertyName("longitude")] double Longitude,
    [property: JsonPropertyName("elevation")] double? Elevation,
    [property: JsonPropertyName("utc_offset_seconds")] int UtcOffsetSeconds,
    [property: JsonPropertyName("current")] OpenMeteoCurrent? Current,
    [property: JsonPropertyName("daily")] OpenMeteoDaily? Daily);

/// <summary>Bloco "current" (horário local do fuso pedido, sem offset).</summary>
public sealed record OpenMeteoCurrent(
    [property: JsonPropertyName("time")] string Time,
    [property: JsonPropertyName("temperature_2m")] decimal? Temperature,
    [property: JsonPropertyName("relative_humidity_2m")] decimal? Humidity,
    [property: JsonPropertyName("weather_code")] int? WeatherCode,
    [property: JsonPropertyName("cloud_cover")] int? CloudCover,
    [property: JsonPropertyName("is_day")] int? IsDay,
    [property: JsonPropertyName("pressure_msl")] decimal? PressureMsl,
    [property: JsonPropertyName("precipitation")] decimal? Precipitation);

public sealed record OpenMeteoDaily(
    [property: JsonPropertyName("time")] IReadOnlyList<string> Time,
    [property: JsonPropertyName("weather_code")] IReadOnlyList<int?> WeatherCode,
    [property: JsonPropertyName("temperature_2m_max")] IReadOnlyList<decimal?> TemperatureMax,
    [property: JsonPropertyName("temperature_2m_min")] IReadOnlyList<decimal?> TemperatureMin,
    [property: JsonPropertyName("precipitation_probability_max")] IReadOnlyList<int?> PrecipitationProbability,
    [property: JsonPropertyName("precipitation_sum")] IReadOnlyList<decimal?> PrecipitationSum);
