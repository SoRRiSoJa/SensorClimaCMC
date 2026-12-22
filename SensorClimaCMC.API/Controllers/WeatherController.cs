using MediatR;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Application.Features.Weather;
using SensorClimaCMC.Contracts.Weather;

namespace SensorClimaCMC.API.Controllers;

/// <summary>
/// Aba Tempo: estação (sensores próprios combinados por média ponderada pela exatidão), previsão regional
/// (Open-Meteo) e mapa de nuvens (NASA GIBS, GOES-East GeoColor).
/// </summary>
[Route("api/weather")]
public sealed class WeatherController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Condições atuais da estação: temperatura, umidade, pressão, eCO2 e eTVOC combinados + derivadas.</summary>
    /// <param name="location">Somente sensores deste local (padrão: todos os ativos).</param>
    /// <param name="ct">Cancelamento.</param>
    [HttpGet("now")]
    [ProducesResponseType<WeatherNowDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Now([FromQuery] string? location, CancellationToken ct) =>
        (await Sender.Send(new GetWeatherNowQuery(location), ct)).ToActionResult(this);

    /// <summary>Séries combinadas por intervalo.</summary>
    /// <param name="quantities">Lista separada por vírgula: temperature, humidity, pressure, sealevelpressure, dewpoint,
    /// heatindex, absolutehumidity, eco2, etvoc.</param>
    /// <param name="from">Início (UTC). Padrão: 24 h atrás.</param>
    /// <param name="to">Fim (UTC). Padrão: agora.</param>
    /// <param name="bucketSeconds">Intervalo (60–86400 s). Padrão: ~144 pontos.</param>
    /// <param name="location">Somente sensores deste local.</param>
    /// <param name="ct">Cancelamento.</param>
    [HttpGet("series")]
    [ProducesResponseType<IReadOnlyList<WeatherSeriesDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Series([FromQuery] string quantities, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int? bucketSeconds, [FromQuery] string? location, CancellationToken ct) =>
        (await Sender.Send(new GetWeatherSeriesQuery(quantities, from, to, bucketSeconds, location), ct)).ToActionResult(this);

    /// <summary>Condição do céu e previsão diária da região (Open-Meteo, em cache; Stale = cópia de reserva).</summary>
    [HttpGet("forecast")]
    [ProducesResponseType<WeatherForecastDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Forecast(CancellationToken ct) =>
        (await Sender.Send(new GetWeatherForecastQuery(), ct)).ToActionResult(this);

    /// <summary>Camadas do mapa (base CARTO/OSM e nuvens NASA GIBS) e instantes disponíveis da imagem de satélite.</summary>
    [HttpGet("map")]
    [ProducesResponseType<WeatherMapDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Map(CancellationToken ct) =>
        (await Sender.Send(new GetWeatherMapQuery(), ct)).ToActionResult(this);
}
