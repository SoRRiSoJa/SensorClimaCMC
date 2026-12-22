using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Contracts.Weather;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Services;

namespace SensorClimaCMC.Application.Features.Weather;

/// <summary>Grandezas da aba Tempo: medidas (combinadas entre sensores) e derivadas.</summary>
public enum WeatherQuantity
{
    Temperature, Humidity, Pressure, SeaLevelPressure, DewPoint, HeatIndex, AbsoluteHumidity, ECO2, ETVOC
}

/// <summary>Regras compartilhadas pelas consultas da aba Tempo (fusão por intervalo e grandezas derivadas).</summary>
internal static class WeatherFusion
{
    public static readonly SensorReadingType[] FusedTypes =
    [
        SensorReadingType.Temperature, SensorReadingType.Humidity, SensorReadingType.Pressure,
        SensorReadingType.ECO2, SensorReadingType.ETVOC
    ];

    public static bool TryParse(string text, out WeatherQuantity quantity) =>
        Enum.TryParse(text.Trim().Replace("-", "").Replace("_", ""), ignoreCase: true, out quantity) && Enum.IsDefined(quantity);

    public static string Code(WeatherQuantity q) => q.ToString().ToLowerInvariant();

    public static string Unit(WeatherQuantity q) => q switch
    {
        WeatherQuantity.Temperature or WeatherQuantity.DewPoint or WeatherQuantity.HeatIndex => "°C",
        WeatherQuantity.Humidity => "%",
        WeatherQuantity.Pressure or WeatherQuantity.SeaLevelPressure => "hPa",
        WeatherQuantity.AbsoluteHumidity => "g/m³",
        WeatherQuantity.ECO2 => "ppm",
        WeatherQuantity.ETVOC => "ppb",
        _ => string.Empty
    };

    /// <summary>Tipos de leitura que cada grandeza precisa.</summary>
    public static IEnumerable<SensorReadingType> Inputs(WeatherQuantity q) => q switch
    {
        WeatherQuantity.Temperature => [SensorReadingType.Temperature],
        WeatherQuantity.Humidity => [SensorReadingType.Humidity],
        WeatherQuantity.Pressure => [SensorReadingType.Pressure],
        WeatherQuantity.SeaLevelPressure => [SensorReadingType.Pressure, SensorReadingType.Temperature],
        WeatherQuantity.DewPoint or WeatherQuantity.HeatIndex or WeatherQuantity.AbsoluteHumidity =>
            [SensorReadingType.Temperature, SensorReadingType.Humidity],
        WeatherQuantity.ECO2 => [SensorReadingType.ECO2],
        WeatherQuantity.ETVOC => [SensorReadingType.ETVOC],
        _ => []
    };

    public static FusionInput ToInput(SensorBucketRow row) =>
        new(row.SensorId, row.SensorName, ParseModel(row.SensorModel), row.Avg);

    public static SensorModel ParseModel(string model) =>
        Enum.TryParse<SensorModel>(model, true, out var m) ? m : SensorModel.Unknown;

    /// <summary>Calcula a grandeza a partir dos valores já combinados de cada tipo; nulo se faltar insumo.</summary>
    public static decimal? Compute(WeatherQuantity q, IReadOnlyDictionary<SensorReadingType, decimal> fused, double? elevation)
    {
        decimal? Get(SensorReadingType t) => fused.TryGetValue(t, out var v) ? v : null;
        var t = (double?)Get(SensorReadingType.Temperature);
        var rh = (double?)Get(SensorReadingType.Humidity);
        var p = (double?)Get(SensorReadingType.Pressure);

        double? value = q switch
        {
            WeatherQuantity.Temperature => t,
            WeatherQuantity.Humidity => rh,
            WeatherQuantity.Pressure => p,
            WeatherQuantity.ECO2 => (double?)Get(SensorReadingType.ECO2),
            WeatherQuantity.ETVOC => (double?)Get(SensorReadingType.ETVOC),
            WeatherQuantity.DewPoint when t is { } a && rh is { } b => Psychrometrics.DewPoint(a, b),
            WeatherQuantity.HeatIndex when t is { } a && rh is { } b => Psychrometrics.HeatIndex(a, b),
            WeatherQuantity.AbsoluteHumidity when t is { } a && rh is { } b => Psychrometrics.AbsoluteHumidity(a, b),
            WeatherQuantity.SeaLevelPressure when p is { } a && t is { } b && elevation is { } h => Psychrometrics.SeaLevelPressure(a, b, h),
            _ => null
        };
        return value is { } v && double.IsFinite(v) ? Math.Round((decimal)v, 2) : null;
    }

    public static FusedValueDto ToDto(this FusionResult result, SensorReadingType type, IReadOnlyDictionary<Guid, DateTime> readAt) => new(
        result.Value, type.Unit(), result.Uncertainty, result.Spread,
        result.Contributions.Select(c => new FusedSensorDto(c.Input.SensorId, c.Input.SensorName, c.Input.Model.ToString(),
            c.Input.Value, Math.Round(c.Weight, 4), c.Excluded, readAt.GetValueOrDefault(c.Input.SensorId))).ToList());
}
