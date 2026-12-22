using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Services;

/// <summary>
/// Regras de normalização e plausibilidade física dos valores enviados pelo firmware.
/// </summary>
public static class ReadingValueNormalizer
{
    /// <summary>
    /// Acima deste valor a pressão é considerada em Pascal (o firmware usa
    /// <c>BME280::readFloatPressure()</c>, que retorna Pa) e é convertida para hPa.
    /// </summary>
    public const decimal PascalThreshold = 2000m;

    public static decimal Normalize(SensorReadingType type, decimal raw)
    {
        var value = type == SensorReadingType.Pressure && raw > PascalThreshold ? raw / 100m : raw;
        return Math.Round(value, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>Contadores (basculadas) só aceitam inteiros: "123.00" vale, "12.5" é lixo.</summary>
    public static bool IsCounter(SensorReadingType type) => type == SensorReadingType.RainTips;

    /// <summary>Faixa fisicamente plausível (limites dos sensores com folga) — fora dela é lixo.</summary>
    public static (decimal Min, decimal Max) PhysicalRange(SensorReadingType type) => type switch
    {
        SensorReadingType.Temperature => (-60m, 125m),
        SensorReadingType.Humidity => (0m, 110m),
        SensorReadingType.Pressure => (300m, 1200m),
        SensorReadingType.Altitude => (-1000m, 10000m),
        SensorReadingType.ECO2 => (0m, 65535m),
        SensorReadingType.ETVOC => (0m, 65535m),
        SensorReadingType.RainTips => (0m, uint.MaxValue),
        _ => (decimal.MinValue, decimal.MaxValue)
    };
}
