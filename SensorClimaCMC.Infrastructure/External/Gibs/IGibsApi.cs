using Refit;

namespace SensorClimaCMC.Infrastructure.External.Gibs;

/// <summary>
/// NASA GIBS WMTS (https://nasa-gibs.github.io/gibs-api-docs/) — público, sem chave.
/// DescribeDomains devolve os instantes disponíveis de uma camada num intervalo:
/// <c>&lt;Domain&gt;2026-12-21T23:20:00Z/2026-12-22T00:40:00Z/PT10M,…&lt;/Domain&gt;</c>.
/// </summary>
public interface IGibsApi
{
    [Get("/wmts/epsg3857/best/1.0.0/{layer}/default/{tileMatrixSet}/all/{range}.xml")]
    Task<string> DescribeDomainsAsync(string layer, string tileMatrixSet, string range, CancellationToken ct);
}
