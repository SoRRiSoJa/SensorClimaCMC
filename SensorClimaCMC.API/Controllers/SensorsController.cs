using MediatR;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Application.Features.Sensors;
using SensorClimaCMC.Contracts.Sensors;

namespace SensorClimaCMC.API.Controllers;

/// <summary>Cadastro e consulta de sensores.</summary>
[Route("api/sensors")]
public sealed class SensorsController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Lista os sensores.</summary>
    /// <param name="activeOnly">Somente ativos.</param>
    /// <param name="ct">Cancelamento.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SensorDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] bool activeOnly = false, CancellationToken ct = default) =>
        (await Sender.Send(new GetSensorsQuery(activeOnly), ct)).ToActionResult(this);

    /// <summary>Obtém um sensor.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<SensorDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        (await Sender.Send(new GetSensorByIdQuery(id), ct)).ToActionResult(this);

    /// <summary>Última leitura no formato da struct do firmware (Bme280Data, Hdc1080Data ou Ccs811Data).</summary>
    [HttpGet("{id:guid}/snapshot")]
    [ProducesResponseType<SensorSnapshotDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Snapshot(Guid id, CancellationToken ct) =>
        (await Sender.Send(new GetSensorSnapshotQuery(id), ct)).ToActionResult(this);

    /// <summary>Cadastra um sensor manualmente (o Worker também cria sensores automaticamente).</summary>
    [HttpPost]
    [ProducesResponseType<SensorDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateSensorRequest request, CancellationToken ct) =>
        (await Sender.Send(new CreateSensorCommand(request.Name, request.Location, request.Model, request.DeviceId), ct))
        .ToCreated(this, nameof(GetById), s => new { id = s.Id });

    /// <summary>Atualiza nome, local, situação e (pluviômetros) a calibração em mm por basculada.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<SensorDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateSensorRequest request, CancellationToken ct) =>
        (await Sender.Send(new UpdateSensorCommand(id, request.Name, request.Location, request.IsActive, request.RainMmPerTip), ct)).ToActionResult(this);

    /// <summary>Remove o sensor e todas as suas leituras.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        (await Sender.Send(new DeleteSensorCommand(id), ct)).ToNoContent(this);
}
