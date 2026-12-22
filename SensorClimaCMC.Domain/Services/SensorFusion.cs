using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Services;

/// <summary>Leitura de um sensor que entra na fusão.</summary>
public sealed record FusionInput(Guid SensorId, string SensorName, SensorModel Model, decimal Value);

/// <summary>Participação de cada sensor: peso normalizado (0–1) ou descartado como discrepante.</summary>
public sealed record FusionContribution(FusionInput Input, double Weight, bool Excluded);

/// <param name="Value">Valor combinado.</param>
/// <param name="Uncertainty">Incerteza (1σ) da combinação: √(1 / Σ 1/σᵢ²).</param>
/// <param name="Spread">Diferença entre o maior e o menor valor dos sensores aceitos.</param>
public sealed record FusionResult(decimal Value, decimal Uncertainty, decimal Spread, IReadOnlyList<FusionContribution> Contributions);

/// <summary>
/// Combina leituras de vários sensores da MESMA grandeza num único valor:
/// <list type="number">
/// <item>Com 3 ou mais sensores, descarta os discrepantes: |x − mediana| &gt; máx(3 × 1,4826 × MAD, 3σ do sensor).</item>
/// <item>Média ponderada pelo inverso da variância (1/σ²), com σ = exatidão típica do datasheet de cada modelo —
/// o sensor mais exato pesa mais (ex.: temperatura HDC1080 ±0,2 °C pesa 6,25× o BME280 ±0,5 °C).</item>
/// </list>
/// É o estimador de mínima variância para medições independentes com erros gaussianos.
/// </summary>
public static class SensorFusion
{
    /// <summary>Exatidão típica (1σ) por modelo e grandeza, conforme os datasheets.</summary>
    public static double Sigma(SensorModel model, SensorReadingType type) => (model, type) switch
    {
        (SensorModel.HDC1080, SensorReadingType.Temperature) => 0.2,   // ±0,2 °C
        (SensorModel.BME280, SensorReadingType.Temperature) => 0.5,    // ±0,5 °C a 25 °C (±1 °C em 0–65 °C)
        (SensorModel.HDC1080, SensorReadingType.Humidity) => 2.0,      // ±2 %UR
        (SensorModel.BME280, SensorReadingType.Humidity) => 3.0,       // ±3 %UR
        (SensorModel.BME280, SensorReadingType.Pressure) => 1.0,       // ±1 hPa
        (SensorModel.BME280, SensorReadingType.Altitude) => 8.5,       // ±1 hPa ≈ ±8,5 m
        (SensorModel.CCS811, SensorReadingType.ECO2) => 50,
        (SensorModel.CCS811, SensorReadingType.ETVOC) => 15,
        // Modelo desconhecido: entra com peso baixo (o pior σ conhecido para a grandeza, × 1,5)
        (_, SensorReadingType.Temperature) => 0.75,
        (_, SensorReadingType.Humidity) => 4.5,
        (_, SensorReadingType.Pressure) => 1.5,
        _ => 1.0
    };

    public static FusionResult? Combine(SensorReadingType type, IReadOnlyList<FusionInput> inputs)
    {
        if (inputs.Count == 0) return null;

        var values = inputs.Select(i => (double)i.Value).ToArray();
        var excluded = new bool[inputs.Count];
        if (inputs.Count >= 3)
        {
            var median = Median(values);
            var mad = Median(values.Select(v => Math.Abs(v - median)).ToArray());
            for (var i = 0; i < inputs.Count; i++)
            {
                var threshold = Math.Max(3 * 1.4826 * mad, 3 * Sigma(inputs[i].Model, type));
                excluded[i] = Math.Abs(values[i] - median) > threshold;
            }
            if (excluded.All(e => e)) Array.Clear(excluded); // nunca descarta todos
        }

        var precision = inputs.Select((input, i) => excluded[i] ? 0 : 1 / Math.Pow(Sigma(input.Model, type), 2)).ToArray();
        var total = precision.Sum();
        var value = precision.Select((p, i) => p * values[i]).Sum() / total;
        var kept = values.Where((_, i) => !excluded[i]).ToArray();

        return new FusionResult(
            Math.Round((decimal)value, 4),
            Math.Round((decimal)Math.Sqrt(1 / total), 4),
            Math.Round((decimal)(kept.Max() - kept.Min()), 4),
            inputs.Select((input, i) => new FusionContribution(input, precision[i] / total, excluded[i])).ToList());
    }

    private static double Median(double[] values)
    {
        var sorted = values.Order().ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
