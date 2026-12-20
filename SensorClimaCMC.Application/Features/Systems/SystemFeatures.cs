using FluentValidation;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Mappings;
using SensorClimaCMC.Contracts.Systems;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Application.Features.Systems;

// ---------- GetMessagingStats ----------
public sealed record GetMessagingStatsQuery : IQuery<MessagingStatsDto>;

internal sealed class GetMessagingStatsQueryHandler(IMessagingStatsReader stats) : IQueryHandler<GetMessagingStatsQuery, MessagingStatsDto>
{
    public async Task<Result<MessagingStatsDto>> Handle(GetMessagingStatsQuery request, CancellationToken ct) =>
        (await stats.GetStatsAsync(ct)).ToDto();
}

// ---------- GetFailedInboxMessages ----------
public sealed record GetFailedInboxMessagesQuery(int Limit = 100) : IQuery<IReadOnlyList<InboxMessageDto>>;

internal sealed class GetFailedInboxMessagesQueryValidator : AbstractValidator<GetFailedInboxMessagesQuery>
{
    public GetFailedInboxMessagesQueryValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 1000);
}

internal sealed class GetFailedInboxMessagesQueryHandler(IInboxRepository inbox)
    : IQueryHandler<GetFailedInboxMessagesQuery, IReadOnlyList<InboxMessageDto>>
{
    public async Task<Result<IReadOnlyList<InboxMessageDto>>> Handle(GetFailedInboxMessagesQuery q, CancellationToken ct)
    {
        var list = await inbox.ListByStatusAsync([InboxMessageStatus.Failed, InboxMessageStatus.DeadLetter], q.Limit, ct);
        return list.Select(m => m.ToDto()).ToList();
    }
}

// ---------- RetryInboxMessage ----------
public sealed record RetryInboxMessageCommand(Guid Id) : ICommand;

internal sealed class RetryInboxMessageCommandHandler(IInboxRepository inbox, TimeProvider clock) : ICommandHandler<RetryInboxMessageCommand>
{
    public async Task<Result> Handle(RetryInboxMessageCommand request, CancellationToken ct)
    {
        var message = await inbox.GetByIdAsync(request.Id, ct);
        if (message is null) return DomainErrors.Message.NotFound(request.Id);
        if (!message.Requeue(clock.GetUtcNow().UtcDateTime)) return DomainErrors.Message.NotRetryable(request.Id);

        await inbox.UpdateAsync(message, ct);
        return Result.Success();
    }
}
