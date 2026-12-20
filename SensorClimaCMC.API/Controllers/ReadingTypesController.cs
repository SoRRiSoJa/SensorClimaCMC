using MediatR;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Application.Features.Readings;
using SensorClimaCMC.Contracts.Readings;

namespace SensorClimaCMC.API.Controllers;

/// <summary>Catálogo de tipos de leitura (unidades e faixas dos mostradores).</summary>
[Route("api/reading-types")]
public sealed class ReadingTypesController(ISender sender) : ApiControllerBase(sender)
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ReadingTypeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        (await Sender.Send(new GetReadingTypesQuery(), ct)).ToActionResult(this);
}
