using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Application.Behaviors;

internal sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var name = typeof(TRequest).Name;
        var sw = Stopwatch.StartNew();
        var response = await next(cancellationToken);
        sw.Stop();

        if (response is Result { IsFailure: true } failure)
            logger.LogWarning("{Request} falhou em {ElapsedMs} ms: {ErrorCode} {ErrorMessage}",
                name, sw.ElapsedMilliseconds, failure.Error.Code, failure.Error.Message);
        else
            logger.LogDebug("{Request} concluído em {ElapsedMs} ms", name, sw.ElapsedMilliseconds);

        return response;
    }
}
