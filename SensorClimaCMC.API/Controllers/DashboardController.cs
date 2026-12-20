using MediatR;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Application.Features.Dashboard;
using SensorClimaCMC.Contracts.Dashboard;

namespace SensorClimaCMC.API.Controllers;

/// <summary>Dados agregados para o painel.</summary>
[Route("api/dashboard")]
public sealed class DashboardController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Sensores ativos com a última leitura de cada grandeza, catálogo de tipos e estado da mensageria.</summary>
    [HttpGet]
    [ProducesResponseType<DashboardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        (await Sender.Send(new GetDashboardQuery(), ct)).ToActionResult(this);
}
