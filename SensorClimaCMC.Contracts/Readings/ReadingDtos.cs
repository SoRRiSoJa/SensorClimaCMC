namespace SensorClimaCMC.Contracts.Readings;

public sealed record ReadingDto(
    Guid Id,
    Guid SensorId,
    string Description,
    int Type,
    string TypeName,
    string Unit,
    decimal Value,
    decimal? RawValue,
    DateTime RegisterDate);

public sealed record LatestReadingDto(
    Guid SensorId,
    string SensorName,
    string Model,
    string? Location,
    int Type,
    string TypeName,
    string Unit,
    decimal Value,
    DateTime RegisterDate);

public sealed record ReadingTypeDto(
    int Id,
    string Code,
    string Name,
    string Unit,
    int Decimals,
    decimal ScaleMin,
    decimal ScaleMax,
    decimal? WarningLow,
    decimal? WarningHigh);

/// <summary>Ponto agregado de série temporal (bucket de tempo).</summary>
public sealed record SeriesPointDto(DateTime Bucket, decimal Avg, decimal Min, decimal Max, int Count);

public sealed record ReadingSeriesDto(Guid SensorId, int Type, string Unit, DateTime From, DateTime To, int BucketSeconds, IReadOnlyList<SeriesPointDto> Points);

public sealed record ReadingStatsDto(Guid SensorId, int Type, string Unit, DateTime From, DateTime To, long Count, decimal? Min, decimal? Max, decimal? Avg, decimal? Last, DateTime? LastAt);
