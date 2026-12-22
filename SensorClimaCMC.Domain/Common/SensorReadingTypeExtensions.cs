using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Common;

public static class SensorReadingTypeExtensions
{
    public static bool IsDefinedType(int type) => Enum.IsDefined(typeof(SensorReadingType), type);

    /// <summary>Unidade de medida exibida (após normalização).</summary>
    public static string Unit(this SensorReadingType type) => type switch
    {
        SensorReadingType.Temperature => "°C",
        SensorReadingType.Humidity => "%",
        SensorReadingType.Pressure => "hPa",
        SensorReadingType.Altitude => "m",
        SensorReadingType.ECO2 => "ppm",
        SensorReadingType.ETVOC => "ppb",
        SensorReadingType.RainTips => "basculadas",
        _ => string.Empty
    };

    /// <summary>Modelos que publicam cada tipo, conforme o firmware.</summary>
    public static bool IsSupportedBy(this SensorReadingType type, SensorModel model) => model switch
    {
        SensorModel.BME280 => type is SensorReadingType.Temperature or SensorReadingType.Humidity
            or SensorReadingType.Pressure or SensorReadingType.Altitude,
        SensorModel.HDC1080 => type is SensorReadingType.Temperature or SensorReadingType.Humidity,
        SensorModel.CCS811 => type is SensorReadingType.ECO2 or SensorReadingType.ETVOC,
        SensorModel.RainGauge => type is SensorReadingType.RainTips,
        _ => true
    };
}
