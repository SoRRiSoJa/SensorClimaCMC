using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Contracts.Realtime;

namespace SensorClimaCMC.Web.Services;

public enum FeedState { Connecting, Live, Reconnecting, Offline }

/// <summary>
/// Singleton: UMA conexão SignalR com a API (<c>/hubs/readings</c>) compartilhada por todos os circuitos Blazor.
/// Distribui cada <see cref="ReadingRegisteredEvent"/> aos componentes inscritos e mantém um buffer curto por
/// sensor/tipo para as mini-séries do painel.
/// </summary>
public sealed class RealtimeFeed : IHostedService, IAsyncDisposable
{
    private const int BufferCapacity = 600;

    private readonly HubConnection _connection;
    private readonly ILogger<RealtimeFeed> _logger;
    private readonly ConcurrentDictionary<(Guid SensorId, int Type), LinkedList<SeriesSample>> _buffers = new();
    private CancellationTokenSource? _startCts;

    public RealtimeFeed(IOptions<ApiOptions> options, ILogger<RealtimeFeed> logger)
    {
        _logger = logger;
        _connection = new HubConnectionBuilder()
            .WithUrl(new Uri(new Uri(options.Value.BaseUrl), RealtimeContract.HubPath))
            .WithAutomaticReconnect(new ForeverRetryPolicy())
            .Build();

        _connection.On<ReadingRegisteredEvent>(RealtimeContract.ReadingRegistered, OnReading);
        _connection.Reconnecting += _ => SetState(FeedState.Reconnecting);
        _connection.Reconnected += _ => SetState(FeedState.Live);
        _connection.Closed += _ => SetState(FeedState.Offline);
    }

    public FeedState State { get; private set; } = FeedState.Connecting;
    public DateTime? LastEventAt { get; private set; }

    /// <summary>Disparado fora do contexto de renderização: componentes devem usar InvokeAsync.</summary>
    public event Action<ReadingRegisteredEvent>? ReadingReceived;
    public event Action<FeedState>? StateChanged;

    public IReadOnlyList<SeriesSample> Recent(Guid sensorId, int type, TimeSpan window)
    {
        if (!_buffers.TryGetValue((sensorId, type), out var buffer)) return [];
        var since = DateTime.UtcNow - window;
        lock (buffer) return buffer.Where(s => s.At >= since).ToList();
    }

    /// <summary>Preenche o buffer com histórico vindo da API (apenas se ainda vazio).</summary>
    public void Seed(Guid sensorId, int type, IEnumerable<SeriesSample> samples)
    {
        var buffer = _buffers.GetOrAdd((sensorId, type), _ => new LinkedList<SeriesSample>());
        lock (buffer)
        {
            if (buffer.Count > 0) return;
            foreach (var s in samples.OrderBy(s => s.At)) buffer.AddLast(s);
            Trim(buffer);
        }
    }

    private void OnReading(ReadingRegisteredEvent evt)
    {
        LastEventAt = DateTime.UtcNow;
        var buffer = _buffers.GetOrAdd((evt.SensorId, evt.Type), _ => new LinkedList<SeriesSample>());
        lock (buffer)
        {
            buffer.AddLast(new SeriesSample(evt.RegisterDate, evt.Value));
            Trim(buffer);
        }

        if (State != FeedState.Live) SetState(FeedState.Live);
        try { ReadingReceived?.Invoke(evt); }
        catch (Exception ex) { _logger.LogWarning(ex, "Assinante do feed falhou"); }
    }

    private static void Trim(LinkedList<SeriesSample> buffer)
    {
        while (buffer.Count > BufferCapacity) buffer.RemoveFirst();
    }

    private Task SetState(FeedState state)
    {
        State = state;
        StateChanged?.Invoke(state);
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _startCts = new CancellationTokenSource();
        _ = ConnectLoopAsync(_startCts.Token); // não bloqueia a subida do Web se a API ainda não estiver no ar
        return Task.CompletedTask;
    }

    private async Task ConnectLoopAsync(CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested && _connection.State == HubConnectionState.Disconnected)
        {
            try
            {
                await _connection.StartAsync(ct);
                await SetState(FeedState.Live);
                _logger.LogInformation("Feed em tempo real conectado");
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                attempt++;
                await SetState(FeedState.Offline);
                var delay = TimeSpan.FromSeconds(Math.Min(30, 2 * attempt));
                _logger.LogWarning("Hub indisponível ({Message}); nova tentativa em {Delay}", ex.Message, delay);
                try { await Task.Delay(delay, ct); } catch (OperationCanceledException) { return; }
            }
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_startCts is not null) await _startCts.CancelAsync();
        await _connection.StopAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _startCts?.Dispose();
        await _connection.DisposeAsync();
    }

    private sealed class ForeverRetryPolicy : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext context) =>
            TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(context.PreviousRetryCount, 5))));
    }
}

public readonly record struct SeriesSample(DateTime At, decimal Value);
