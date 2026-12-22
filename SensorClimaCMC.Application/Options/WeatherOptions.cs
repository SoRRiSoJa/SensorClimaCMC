using System.ComponentModel.DataAnnotations;

namespace SensorClimaCMC.Application.Options;

/// <summary>
/// Seção <c>Weather</c>: local da estação (previsão e mapa) e fontes públicas.
/// Previsão: Open-Meteo (sem chave). Nuvens: NASA GIBS, GOES-East ABI GeoColor (sem chave, 10 min).
/// </summary>
public sealed class WeatherOptions
{
    public const string SectionName = "Weather";

    /// <summary>Latitude da estação (padrão: centro de São Paulo — ajuste para o seu local).</summary>
    [Range(-90, 90)] public double Latitude { get; set; } = -23.5505;
    [Range(-180, 180)] public double Longitude { get; set; } = -46.6333;
    [Required, StringLength(80)] public string LocationName { get; set; } = "Minha estação";
    /// <summary>Altitude (m) para reduzir a pressão ao nível do mar. Vazio = altitude do modelo do Open-Meteo.</summary>
    [Range(-500, 9000)] public double? ElevationMeters { get; set; }

    [Range(1, 16)] public int ForecastDays { get; set; } = 5;
    [Range(1, 180)] public int ForecastCacheMinutes { get; set; } = 15;

    /// <summary>Sensor sem leitura há mais que isso fica fora do "agora".</summary>
    [Range(1, 1440)] public int StaleAfterMinutes { get; set; } = 10;

    [Range(1, 24)] public int SatelliteHours { get; set; } = 3;
    [Range(1, 60)] public int SatelliteCacheMinutes { get; set; } = 5;
    [Range(2, 12)] public int MapZoom { get; set; } = 6;

    [Required, Url] public string OpenMeteoBaseUrl { get; set; } = "https://api.open-meteo.com";
    [Required, Url] public string GibsBaseUrl { get; set; } = "https://gibs.earthdata.nasa.gov";
    [Required] public string SatelliteLayer { get; set; } = "GOES-East_ABI_GeoColor";
    [Required] public string SatelliteTileMatrixSet { get; set; } = "GoogleMapsCompatible_Level7";
    [Range(1, 12)] public int SatelliteMaxNativeZoom { get; set; } = 7;
}
