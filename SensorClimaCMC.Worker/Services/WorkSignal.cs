namespace SensorClimaCMC.Worker.Services;

/// <summary>
/// Sinal assíncrono "há trabalho": acorda o loop de processamento imediatamente
/// em vez de esperar o próximo polling (menor latência ponta a ponta).
/// </summary>
public abstract class WorkSignal
{
    private readonly SemaphoreSlim _semaphore = new(0, 1);

    public void Notify()
    {
        try { if (_semaphore.CurrentCount == 0) _semaphore.Release(); }
        catch (SemaphoreFullException) { /* já sinalizado */ }
    }

    /// <summary>Espera um sinal ou o timeout (polling de segurança).</summary>
    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct) => await _semaphore.WaitAsync(timeout, ct);
}

public sealed class InboxSignal : WorkSignal;

public sealed class OutboxSignal : WorkSignal;
