using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Refit;
using SensorClimaCMC.Application.Abstractions.External;
using SensorClimaCMC.Application.Options;

namespace SensorClimaCMC.Infrastructure.External.Gibs;

/// <summary>Quadros disponíveis da camada de satélite (GIBS DescribeDomains), em cache por alguns minutos.</summary>
internal sealed partial class GibsSatelliteProvider(
    IGibsApi api,
    IMemoryCache cache,
    IOptions<WeatherOptions> options,
    ILogger<GibsSatelliteProvider> logger) : ISatelliteImageryProvider
{
    private const int MaxFrames = 288;

    public async Task<IReadOnlyList<DateTime>?> GetFramesAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var o = options.Value;
        // Chave por janela arredondada a 10 min: várias telas compartilham a mesma resposta
        var key = $"weather:frames:{o.SatelliteLayer}:{(to - from).TotalMinutes:0}:{to.Ticks / TimeSpan.TicksPerMinute / 10}";
        if (cache.TryGetValue(key, out IReadOnlyList<DateTime>? cached)) return cached;

        try
        {
            var range = $"{Iso(from)}--{Iso(to)}";
            var xml = await api.DescribeDomainsAsync(o.SatelliteLayer, o.SatelliteTileMatrixSet, range, ct);
            var frames = ParseDomains(xml, from, to);
            cache.Set(key, frames, TimeSpan.FromMinutes(o.SatelliteCacheMinutes));
            return frames;
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException or TaskCanceledException or XmlException or FormatException
                                       && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "NASA GIBS indisponível");
            return null;
        }
    }

    /// <summary>Expande "início/fim/PT10M,instante,…" em instantes UTC dentro de [from, to].</summary>
    internal static IReadOnlyList<DateTime> ParseDomains(string xml, DateTime from, DateTime to)
    {
        var match = DomainRegex().Match(xml);
        if (!match.Success) return [];
        var frames = new SortedSet<DateTime>();
        foreach (var part in match.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split('/');
            var start = Parse(pieces[0]);
            var end = pieces.Length > 1 ? Parse(pieces[1]) : start;
            var step = pieces.Length > 2 ? XmlConvert.ToTimeSpan(pieces[2]) : TimeSpan.Zero;
            for (var t = start; t <= end && frames.Count < MaxFrames; t = step > TimeSpan.Zero ? t + step : end.AddTicks(1))
                if (t >= from && t <= to) frames.Add(t);
        }
        return frames.ToList();
    }

    private static DateTime Parse(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private static string Iso(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"<Domain>([^<]*)</Domain>")]
    private static partial Regex DomainRegex();
}
