using SensorClimaCMC.Contracts.Readings;

namespace SensorClimaCMC.Web.Components.Gauges;

/// <summary>
/// Uma série de um gráfico comparativo. <paramref name="Slot"/> é a posição fixa (1–8) na paleta categórica
/// (<c>--series-N</c> em app.css): a cor acompanha o sensor, nunca a ordem/valor.
/// </summary>
public sealed record ChartSeries(string Name, string ShortName, int Slot, IReadOnlyList<SeriesPointDto> Points);

/// <summary>Linha do comparativo de faixas: mínima → máxima no período, média e leitura atual.</summary>
public sealed record RangeRow(string Name, int Slot, decimal? Min, decimal? Avg, decimal? Max, decimal? Now);
