using MediatR;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Application.Features.Readings;
using SensorClimaCMC.Contracts.Common;
using SensorClimaCMC.Contracts.Readings;

namespace SensorClimaCMC.API.Controllers;

/// <summary>Consultas de leituras (histórico, últimas, séries e estatísticas).</summary>
[Route("api/readings")]
public sealed class ReadingsController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Histórico paginado, do mais recente para o mais antigo.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ReadingDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] Guid? sensorId, [FromQuery] int? type, [FromQuery] DateTime? from,
        [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        (await Sender.Send(new GetReadingsQuery(sensorId, type, from, to, page, pageSize), ct)).ToActionResult(this);

    /// <summary>Última leitura de cada sensor/tipo.</summary>
    [HttpGet("latest")]
    [ProducesResponseType<IReadOnlyList<LatestReadingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Latest([FromQuery] Guid? sensorId, CancellationToken ct) =>
        (await Sender.Send(new GetLatestReadingsQuery(sensorId), ct)).ToActionResult(this);

    /// <summary>Série temporal agregada (média, mínimo e máximo por intervalo).</summary>
    /// <param name="sensorId">Sensor.</param>
    /// <param name="type">Tipo (1 temperatura, 2 umidade, 3 pressão, 4 altitude, 6 eCO2, 7 eTVOC, 8 basculadas acumuladas — para chuva em mm use /api/rain/series).</param>
    /// <param name="from">Início (UTC). Padrão: 1 hora atrás.</param>
    /// <param name="to">Fim (UTC). Padrão: agora.</param>
    /// <param name="bucketSeconds">Tamanho do intervalo em segundos. Padrão: automático (~240 pontos).</param>
    /// <param name="ct">Cancelamento.</param>
    [HttpGet("series")]
    [ProducesResponseType<ReadingSeriesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Series([FromQuery] Guid sensorId, [FromQuery] int type, [FromQuery] DateTime? from,
        [FromQuery] DateTime? to, [FromQuery] int? bucketSeconds, CancellationToken ct) =>
        (await Sender.Send(new GetReadingSeriesQuery(sensorId, type, from, to, bucketSeconds), ct)).ToActionResult(this);

    /// <summary>Mínimo, máximo, média e última leitura no período (padrão: 24 h).</summary>
    [HttpGet("stats")]
    [ProducesResponseType<ReadingStatsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Stats([FromQuery] Guid sensorId, [FromQuery] int type, [FromQuery] DateTime? from,
        [FromQuery] DateTime? to, CancellationToken ct) =>
        (await Sender.Send(new GetReadingStatsQuery(sensorId, type, from, to), ct)).ToActionResult(this);
}
