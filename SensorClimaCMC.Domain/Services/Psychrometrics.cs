namespace SensorClimaCMC.Domain.Services;

/// <summary>
/// Grandezas derivadas de temperatura (°C), umidade relativa (%) e pressão (hPa).
/// Fórmulas de referência citadas em cada método; entradas fora da validade retornam <c>null</c>.
/// </summary>
public static class Psychrometrics
{
    // Constantes de Magnus (Sonntag 1990), válidas de -45 °C a 60 °C sobre água
    private const double MagnusA = 17.62, MagnusB = 243.12;

    /// <summary>Ponto de orvalho (°C) pela fórmula de Magnus-Tetens.</summary>
    public static double? DewPoint(double temperatureC, double relativeHumidity)
    {
        if (relativeHumidity is <= 0 or > 100 || temperatureC is < -45 or > 60) return null;
        var gamma = Math.Log(relativeHumidity / 100) + MagnusA * temperatureC / (MagnusB + temperatureC);
        return MagnusB * gamma / (MagnusA - gamma);
    }

    /// <summary>
    /// Índice de calor / sensação térmica (°C) — algoritmo do NOAA/NWS: fórmula simples de Steadman e, a partir
    /// de 80 °F (26,7 °C), regressão de Rothfusz com os ajustes de umidade baixa e alta.
    /// Abaixo de ~27 °C o resultado fica praticamente igual à temperatura do ar.
    /// </summary>
    public static double? HeatIndex(double temperatureC, double relativeHumidity)
    {
        if (relativeHumidity is < 0 or > 100) return null;
        var t = temperatureC * 9 / 5 + 32;
        var rh = relativeHumidity;
        var hi = 0.5 * (t + 61 + (t - 68) * 1.2 + rh * 0.094);
        if ((hi + t) / 2 >= 80)
        {
            hi = -42.379 + 2.04901523 * t + 10.14333127 * rh - 0.22475541 * t * rh - 0.00683783 * t * t
                 - 0.05481717 * rh * rh + 0.00122874 * t * t * rh + 0.00085282 * t * rh * rh - 0.00000199 * t * t * rh * rh;
            if (rh < 13 && t is >= 80 and <= 112)
                hi -= (13 - rh) / 4 * Math.Sqrt((17 - Math.Abs(t - 95)) / 17);
            else if (rh > 85 && t is >= 80 and <= 87)
                hi += (rh - 85) / 10 * ((87 - t) / 5);
        }
        return (hi - 32) * 5 / 9;
    }

    /// <summary>Umidade absoluta (g/m³): pressão de vapor (Magnus) pela lei dos gases ideais.</summary>
    public static double? AbsoluteHumidity(double temperatureC, double relativeHumidity)
    {
        if (relativeHumidity is < 0 or > 100 || temperatureC is < -45 or > 60) return null;
        var saturation = 6.112 * Math.Exp(17.67 * temperatureC / (temperatureC + 243.5)); // hPa
        return saturation * relativeHumidity * 2.1674 / (273.15 + temperatureC);
    }

    /// <summary>
    /// Pressão reduzida ao nível do mar (hPa) pela fórmula hipsométrica usada pela Bosch para o BME280
    /// (atmosfera padrão, gradiente de 6,5 K/km). O BME280 mede a pressão da estação; a previsão usa o nível do mar.
    /// Resultado fora de 870–1090 hPa (recordes mundiais) é descartado: indica que o sensor já envia pressão
    /// ao nível do mar (ex.: o simulador) ou que a altitude configurada está errada.
    /// </summary>
    public static double? SeaLevelPressure(double stationPressureHpa, double temperatureC, double elevationMeters)
    {
        if (stationPressureHpa <= 0) return null;
        var h = elevationMeters;
        var slp = stationPressureHpa * Math.Pow(1 - 0.0065 * h / (temperatureC + 0.0065 * h + 273.15), -5.257);
        return slp is >= MinPlausibleSeaLevelHpa and <= MaxPlausibleSeaLevelHpa ? slp : null;
    }

    public const double MinPlausibleSeaLevelHpa = 870, MaxPlausibleSeaLevelHpa = 1090;
}
