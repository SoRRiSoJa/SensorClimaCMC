using FluentValidation;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Messaging;

namespace SensorClimaCMC.Application.Ingestion;

/// <summary>
/// Inbox — passo 1: grava a mensagem recebida do broker. Retorna <c>true</c> se foi inserida
/// ou <c>false</c> se era duplicata (já existia o mesmo MessageId).
/// </summary>
public sealed record ReceiveBrokerMessageCommand(string MessageId, string Source, string Topic, string Payload) : ICommand<bool>;

internal sealed class ReceiveBrokerMessageCommandValidator : AbstractValidator<ReceiveBrokerMessageCommand>
{
    public ReceiveBrokerMessageCommandValidator()
    {
        RuleFor(x => x.MessageId).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Source).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Topic).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Payload).NotNull();
    }
}

internal sealed class ReceiveBrokerMessageCommandHandler(IInboxRepository inbox, TimeProvider clock)
    : ICommandHandler<ReceiveBrokerMessageCommand, bool>
{
    public async Task<Result<bool>> Handle(ReceiveBrokerMessageCommand request, CancellationToken cancellationToken)
    {
        var message = InboxMessage.Create(request.MessageId, request.Source, request.Topic, request.Payload, clock.GetUtcNow().UtcDateTime);
        return await inbox.TryAddAsync(message, cancellationToken);
    }
}
