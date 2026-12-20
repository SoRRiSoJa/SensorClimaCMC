namespace SensorClimaCMC.Domain.Messaging;

/// <summary>Backoff exponencial com teto: base · 2^(tentativa-1), limitado a <see cref="MaxDelay"/>.</summary>
public sealed record RetryPolicy(int MaxAttempts, TimeSpan BaseDelay, TimeSpan MaxDelay)
{
    public static readonly RetryPolicy Default = new(8, TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(5));

    public TimeSpan DelayFor(int attempt)
    {
        if (attempt <= 1) return BaseDelay;
        var factor = Math.Pow(2, Math.Min(attempt - 1, 30));
        var ms = Math.Min(BaseDelay.TotalMilliseconds * factor, MaxDelay.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(ms);
    }
}
