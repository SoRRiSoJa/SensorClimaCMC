using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SensorClimaCMC.Contracts.Common;
using SensorClimaCMC.Contracts.Dashboard;
using SensorClimaCMC.Contracts.Rain;
using SensorClimaCMC.Contracts.Readings;
using SensorClimaCMC.Contracts.Sensors;
using SensorClimaCMC.Contracts.Systems;
using SensorClimaCMC.Contracts.Weather;

namespace SensorClimaCMC.Web.Services;

/// <summary>Resultado de uma operação de escrita na API (mensagem do ProblemDetails em caso de erro).</summary>
public sealed record ApiOutcome(bool Success, string? Error)
{
    public static readonly ApiOutcome Ok = new(true, null);
}

/// <summary>Cliente tipado da API REST (HttpClient gerenciado pelo IHttpClientFactory).</summary>
public sealed class SensorClimaApiClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<DashboardDto?> GetDashboardAsync(CancellationToken ct = default) =>
        http.GetFromJsonAsync<DashboardDto>("api/dashboard", Json, ct);

    public async Task<IReadOnlyList<SensorDto>> GetSensorsAsync(CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<SensorDto>>("api/sensors", Json, ct) ?? [];

    public async Task<SensorDto?> GetSensorAsync(Guid id, CancellationToken ct = default)
    {
        using var response = await http.GetAsync($"api/sensors/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<SensorDto>(Json, ct);
    }

    public Task<SensorSnapshotDto?> GetSnapshotAsync(Guid id, CancellationToken ct = default) =>
        http.GetFromJsonAsync<SensorSnapshotDto>($"api/sensors/{id}/snapshot", Json, ct);

    public async Task<IReadOnlyList<ReadingTypeDto>> GetReadingTypesAsync(CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<ReadingTypeDto>>("api/reading-types", Json, ct) ?? [];

    public Task<ReadingSeriesDto?> GetSeriesAsync(Guid sensorId, int type, DateTime from, DateTime to, int? bucketSeconds = null, CancellationToken ct = default)
    {
        var url = $"api/readings/series?sensorId={sensorId}&type={type}&from={Iso(from)}&to={Iso(to)}";
        if (bucketSeconds is { } b) url += $"&bucketSeconds={b}";
        return http.GetFromJsonAsync<ReadingSeriesDto>(url, Json, ct);
    }

    /// <summary>Chuva (mm) por intervalo; <paramref name="origin"/> alinha os intervalos (ex.: meia-noite local).</summary>
    public Task<RainSeriesDto?> GetRainSeriesAsync(Guid sensorId, DateTime from, DateTime to, int? bucketSeconds = null,
        DateTime? origin = null, CancellationToken ct = default)
    {
        var url = $"api/rain/series?sensorId={sensorId}&from={Iso(from)}&to={Iso(to)}";
        if (bucketSeconds is { } b) url += $"&bucketSeconds={b}";
        if (origin is { } o) url += $"&origin={Iso(o)}";
        return http.GetFromJsonAsync<RainSeriesDto>(url, Json, ct);
    }

    public Task<ReadingStatsDto?> GetStatsAsync(Guid sensorId, int type, DateTime from, DateTime to, CancellationToken ct = default) =>
        http.GetFromJsonAsync<ReadingStatsDto>($"api/readings/stats?sensorId={sensorId}&type={type}&from={Iso(from)}&to={Iso(to)}", Json, ct);

    public Task<PagedResult<ReadingDto>?> GetReadingsAsync(Guid? sensorId, int? type, DateTime? from, DateTime? to, int page, int pageSize, CancellationToken ct = default)
    {
        var query = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (sensorId is { } s) query.Add($"sensorId={s}");
        if (type is { } t) query.Add($"type={t}");
        if (from is { } f) query.Add($"from={Iso(f)}");
        if (to is { } e) query.Add($"to={Iso(e)}");
        return http.GetFromJsonAsync<PagedResult<ReadingDto>>($"api/readings?{string.Join('&', query)}", Json, ct);
    }

    public async Task<ApiOutcome> UpdateSensorAsync(Guid id, UpdateSensorRequest request, CancellationToken ct = default) =>
        await OutcomeAsync(await http.PutAsJsonAsync($"api/sensors/{id}", request, Json, ct), ct);

    public Task<MessagingStatsDto?> GetMessagingAsync(CancellationToken ct = default) =>
        http.GetFromJsonAsync<MessagingStatsDto>("api/system/messaging", Json, ct);

    public async Task<IReadOnlyList<InboxMessageDto>> GetFailedInboxAsync(int limit = 100, CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<InboxMessageDto>>($"api/system/inbox/failed?limit={limit}", Json, ct) ?? [];

    public async Task<ApiOutcome> RetryInboxAsync(Guid id, CancellationToken ct = default) =>
        await OutcomeAsync(await http.PostAsync($"api/system/inbox/{id}/retry", null, ct), ct);

    // ---------- Aba Tempo ----------

    /// <summary>Condições atuais da estação (sensores combinados + grandezas derivadas).</summary>
    public Task<WeatherNowDto?> GetWeatherNowAsync(CancellationToken ct = default) =>
        http.GetFromJsonAsync<WeatherNowDto>("api/weather/now", Json, ct);

    /// <summary>Séries combinadas; <paramref name="quantities"/> = códigos separados por vírgula (temperature, dewpoint…).</summary>
    public async Task<IReadOnlyList<WeatherSeriesDto>> GetWeatherSeriesAsync(string quantities, DateTime from, DateTime to,
        int? bucketSeconds = null, CancellationToken ct = default)
    {
        var url = $"api/weather/series?quantities={Uri.EscapeDataString(quantities)}&from={Iso(from)}&to={Iso(to)}";
        if (bucketSeconds is { } b) url += $"&bucketSeconds={b}";
        return await http.GetFromJsonAsync<List<WeatherSeriesDto>>(url, Json, ct) ?? [];
    }

    /// <summary>Previsão regional; nulo quando a fonte externa está fora (HTTP 503).</summary>
    public async Task<WeatherForecastDto?> GetWeatherForecastAsync(CancellationToken ct = default)
    {
        using var response = await http.GetAsync("api/weather/forecast", ct);
        if (response.StatusCode == HttpStatusCode.ServiceUnavailable) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<WeatherForecastDto>(Json, ct);
    }

    public Task<WeatherMapDto?> GetWeatherMapAsync(CancellationToken ct = default) =>
        http.GetFromJsonAsync<WeatherMapDto>("api/weather/map", Json, ct);

    private static string Iso(DateTime value) => Uri.EscapeDataString(value.ToUniversalTime().ToString("O"));

    private static async Task<ApiOutcome> OutcomeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using (response)
        {
            if (response.IsSuccessStatusCode) return ApiOutcome.Ok;
            try
            {
                var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json, ct);
                if (problem.TryGetProperty("title", out var title)) return new ApiOutcome(false, title.GetString());
            }
            catch (JsonException) { /* corpo não é ProblemDetails */ }
            return new ApiOutcome(false, $"Falha na API ({(int)response.StatusCode}).");
        }
    }
}
