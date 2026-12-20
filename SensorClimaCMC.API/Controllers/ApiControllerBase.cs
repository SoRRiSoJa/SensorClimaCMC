using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace SensorClimaCMC.API.Controllers;

[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase(ISender sender) : ControllerBase
{
    protected ISender Sender { get; } = sender;
}
