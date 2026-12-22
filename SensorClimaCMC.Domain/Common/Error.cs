namespace SensorClimaCMC.Domain.Common;

/// <summary>Categoria de erro — usada pela API para escolher o status HTTP.</summary>
public enum ErrorType
{
    Failure = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    /// <summary>Dependência externa fora do ar (ex.: previsão do tempo) — HTTP 503.</summary>
    Unavailable = 4
}

/// <summary>Erro de negócio esperado (Result Pattern).</summary>
public sealed record Error(string Code, string Message, ErrorType Type = ErrorType.Failure)
{
    public static readonly Error None = new(string.Empty, string.Empty);

    public IReadOnlyDictionary<string, string[]>? Details { get; init; }

    public static Error Failure(string code, string message) => new(code, message);
    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
    public static Error Unavailable(string code, string message) => new(code, message, ErrorType.Unavailable);

    public override string ToString() => $"{Code}: {Message}";
}
