using MediatR;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Application.Features.Systems;
using SensorClimaCMC.Contracts.Systems;

namespace SensorClimaCMC.API.Controllers;

/// <summary>Operação da mensageria (Inbox/Outbox).</summary>
[Route("api/system")]
public sealed class SystemController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Contadores de Inbox/Outbox por situação.</summary>
    [HttpGet("messaging")]
    [ProducesResponseType<MessagingStatsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Messaging(CancellationToken ct) =>
        (await Sender.Send(new GetMessagingStatsQuery(), ct)).ToActionResult(this);

    /// <summary>Mensagens rejeitadas (Failed) ou esgotadas (DeadLetter).</summary>
    [HttpGet("inbox/failed")]
    [ProducesResponseType<IReadOnlyList<InboxMessageDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> FailedInbox([FromQuery] int limit = 100, CancellationToken ct = default) =>
        (await Sender.Send(new GetFailedInboxMessagesQuery(limit), ct)).ToActionResult(this);

    /// <summary>Devolve uma mensagem com falha para a fila de processamento.</summary>
    [HttpPost("inbox/{id:guid}/retry")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct) =>
        (await Sender.Send(new RetryInboxMessageCommand(id), ct)).ToNoContent(this);
}
