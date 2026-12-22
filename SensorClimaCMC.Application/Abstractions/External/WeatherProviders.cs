namespace SensorClimaCMC.Application.Abstractions.External;

public sealed record ForecastCurrent(DateTime ObservedAtUtc, int WeatherCode, bool IsDay, int? CloudCover, decimal? Temperature,
    decimal? Humidity, decimal? PressureMsl, decimal? Precipitation);

public sealed record ForecastDay(DateOnly Date, int WeatherCode, decimal? TemperatureMax, decimal? TemperatureMin,
    int? PrecipitationProbability, decimal? PrecipitationSum);

/// <param name="Stale">Veio do cache porque a fonte falhou (stale-if-error).</param>
public sealed record ForecastData(double Latitude, double Longitude, double? Elevation, DateTime FetchedAtUtc, bool Stale,
    ForecastCurrent Current, IReadOnlyList<ForecastDay> Daily);

/// <summary>Previsão regional (implementação: Open-Meteo via Refit, com cache).</summary>
public interface IWeatherForecastProvider
{
    /// <summary>Nulo quando a fonte está fora do ar e não há cópia em cache.</summary>
    Task<ForecastData?> GetForecastAsync(CancellationToken ct = default);
}

/// <summary>Instantes disponíveis da imagem de satélite (implementação: NASA GIBS DescribeDomains via Refit, com cache).</summary>
public interface ISatelliteImageryProvider
{
    /// <summary>Instantes UTC entre <paramref name="from"/> e <paramref name="to"/>; nulo se a fonte falhar.</summary>
    Task<IReadOnlyList<DateTime>?> GetFramesAsync(DateTime from, DateTime to, CancellationToken ct = default);
}
