using System.Collections.Concurrent;
using System.Reflection;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Application.Behaviors;

/// <summary>Cria <c>Result</c>/<c>Result&lt;T&gt;</c> de falha para um tipo de resposta genérico.</summary>
internal static class ResultFactory
{
    private static readonly ConcurrentDictionary<Type, Func<Error, object>> Cache = new();

    private static readonly MethodInfo GenericFailure = typeof(Result)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(Result.Failure) && m.IsGenericMethodDefinition);

    public static bool IsResultType(Type type) => typeof(Result).IsAssignableFrom(type);

    public static TResponse Failure<TResponse>(Error error)
    {
        var factory = Cache.GetOrAdd(typeof(TResponse), static t =>
        {
            if (t == typeof(Result)) return e => Result.Failure(e);
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Result<>))
            {
                var method = GenericFailure.MakeGenericMethod(t.GetGenericArguments()[0]);
                return e => method.Invoke(null, [e])!;
            }
            throw new InvalidOperationException($"{t.Name} não é um tipo Result.");
        });
        return (TResponse)factory(error);
    }
}
