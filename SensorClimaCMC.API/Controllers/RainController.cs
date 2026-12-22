using MediatR;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Application.Features.Rain;
using SensorClimaCMC.Contracts.Rain;

namespace SensorClimaCMC.API.Controllers;

/// <summary>Chuva medida pelos pluviômetros (mm calculados a partir do contador de basculadas).</summary>
[Route("api/rain")]
public sealed class RainController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Chuva por intervalo (mm), total, intensidade dos últimos 15 min (mm/h) e último relato.</summary>
    /// <param name="sensorId">Pluviômetro.</param>
    /// <param name="from">Início (UTC). Padrão: 24 h atrás.</param>
    /// <param name="to">Fim (UTC). Padrão: agora.</param>
    /// <param name="bucketSeconds">Intervalo em segundos (60–86400). Padrão: 5 min, 15 min, 1 h ou 1 dia conforme o período.</param>
    /// <param name="origin">Instante que alinha os intervalos (ex.: meia-noite local, para totais por dia). Padrão: 2000-01-01 UTC.</param>
    /// <param name="ct">Cancelamento.</param>
    [HttpGet("series")]
    [ProducesResponseType<RainSeriesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Series([FromQuery] Guid sensorId, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int? bucketSeconds, [FromQuery] DateTime? origin, CancellationToken ct) =>
        (await Sender.Send(new GetRainSeriesQuery(sensorId, from, to, bucketSeconds, origin), ct)).ToActionResult(this);
}
