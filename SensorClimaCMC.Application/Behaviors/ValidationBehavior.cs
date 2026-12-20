using FluentValidation;
using MediatR;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Application.Behaviors;

/// <summary>Executa os validators FluentValidation e converte falhas em <see cref="Result"/> (sem exceção).</summary>
internal sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!validators.Any()) return await next(cancellationToken);

        var context = new ValidationContext<TRequest>(request);
        var results = await Task.WhenAll(validators.Select(v => v.ValidateAsync(context, cancellationToken)));
        var failures = results.SelectMany(r => r.Errors).Where(f => f is not null).ToList();
        if (failures.Count == 0) return await next(cancellationToken);

        var details = failures
            .GroupBy(f => f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        var error = Error.Validation("Validation", string.Join(" ", failures.Select(f => f.ErrorMessage).Distinct())) with
        {
            Details = details
        };

        if (ResultFactory.IsResultType(typeof(TResponse))) return ResultFactory.Failure<TResponse>(error);
        throw new ValidationException(failures);
    }
}
