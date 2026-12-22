namespace SensorClimaCMC.Contracts.Weather;

// ---------- Estação: sensores combinados ----------

/// <summary>Participação de um sensor no valor combinado (peso 0–1; descartado = discrepante).</summary>
public sealed record FusedSensorDto(Guid SensorId, string SensorName, string Model, decimal Value, double Weight, bool Excluded, DateTime At);

/// <summary>Valor combinado de todos os sensores de uma grandeza (média ponderada por exatidão, sem discrepantes).</summary>
/// <param name="Uncertainty">Incerteza (1σ) da combinação.</param>
/// <param name="Spread">Diferença entre o maior e o menor sensor aceito.</param>
public sealed record FusedValueDto(decimal Value, string Unit, decimal Uncertainty, decimal Spread, IReadOnlyList<FusedSensorDto> Sensors);

/// <summary>Condições atuais da estação (somente sensores próprios, ao vivo) e grandezas derivadas.</summary>
/// <param name="PressureTrend3h">Variação da pressão combinada nas últimas 3 h (hPa); nulo sem histórico suficiente.</param>
/// <param name="ElevationMeters">Altitude usada para reduzir a pressão ao nível do mar.</param>
public sealed record WeatherNowDto(
    DateTime GeneratedAt,
    string? Location,
    FusedValueDto? Temperature,
    FusedValueDto? Humidity,
    FusedValueDto? Pressure,
    FusedValueDto? ECO2,
    FusedValueDto? ETVOC,
    decimal? DewPoint,
    decimal? HeatIndex,
    decimal? AbsoluteHumidity,
    decimal? SeaLevelPressure,
    decimal? PressureTrend3h,
    double? ElevationMeters,
    DateTime? LastReadingAt);

public sealed record WeatherPointDto(DateTime Bucket, decimal Value, int Sensors);

/// <summary>Série combinada de uma grandeza (ex.: temperature, dewpoint) por intervalo.</summary>
public sealed record WeatherSeriesDto(string Quantity, string Unit, DateTime From, DateTime To, int BucketSeconds, string? Location,
    IReadOnlyList<WeatherPointDto> Points);

// ---------- Previsão regional (Open-Meteo) ----------

/// <param name="Icon">Chave do ícone: clear, partly, cloudy, fog, drizzle, rain, showers, storm, snow (+ "-night").</param>
public sealed record CurrentConditionsDto(DateTime ObservedAt, int WeatherCode, string Condition, string Icon, bool IsDay, int? CloudCover,
    decimal? Temperature, decimal? Humidity, decimal? PressureMsl, decimal? Precipitation);

public sealed record DailyForecastDto(DateOnly Date, int WeatherCode, string Condition, string Icon, decimal? TemperatureMax,
    decimal? TemperatureMin, int? PrecipitationProbability, decimal? PrecipitationSum);

public sealed record WeatherForecastDto(string LocationName, double Latitude, double Longitude, double? Elevation, string Source,
    DateTime FetchedAt, bool Stale, CurrentConditionsDto Current, IReadOnlyList<DailyForecastDto> Daily);

// ---------- Mapa (camadas públicas) ----------

/// <param name="UrlTemplate">Modelo Leaflet ({z}/{x}/{y}; satélite também {time}).</param>
public sealed record MapLayerDto(string Name, string UrlTemplate, string Attribution, int MaxNativeZoom, int MaxZoom);

/// <param name="BaseLight">Fundo no tema claro (abaixo das nuvens).</param>
/// <param name="BaseDark">Fundo no tema escuro.</param>
/// <param name="Overlays">Camadas acima das nuvens (fronteiras/litoral e nomes), na ordem de desenho.</param>
/// <param name="Frames">Instantes (UTC) disponíveis da camada de satélite, do mais antigo ao mais recente.</param>
public sealed record WeatherMapDto(double Latitude, double Longitude, int Zoom, string LocationName,
    MapLayerDto BaseLight, MapLayerDto BaseDark, IReadOnlyList<MapLayerDto> Overlays,
    MapLayerDto Satellite, string SatelliteLatestUrl, IReadOnlyList<DateTime> Frames);
