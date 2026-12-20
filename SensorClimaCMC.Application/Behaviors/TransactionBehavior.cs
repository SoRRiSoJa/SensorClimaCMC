using MediatR;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Application.Behaviors;

/// <summary>
/// Envolve comandos em transação. Se já houver transação ativa (ex.: InboxProcessor), reutiliza-a.
/// Resultado de falha → rollback.
/// </summary>
internal sealed class TransactionBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not ICommandBase || unitOfWork.HasActiveTransaction)
            return await next(cancellationToken);

        await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var response = await next(cancellationToken);
            if (response is Result { IsFailure: true })
                await unitOfWork.RollbackAsync(cancellationToken);
            else
                await unitOfWork.CommitAsync(cancellationToken);
            return response;
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
