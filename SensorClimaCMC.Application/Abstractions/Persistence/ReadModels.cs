namespace SensorClimaCMC.Application.Abstractions.Persistence;

// Modelos de leitura (lado Query do CQRS): linhas retornadas diretamente pelo Dapper.

public sealed record LatestReadingRow(
    Guid SensorId, string SensorName, string SensorModel, string? SensorLocation, bool SensorIsActive,
    DateTime? SensorLastReadingAt, int Type, string TypeName, string Unit, decimal Value, DateTime RegisterDate);

public sealed record ReadingRow(
    Guid Id, Guid SensorId, string Description, int Type, string TypeName, string Unit,
    decimal Value, decimal? RawValue, DateTime RegisterDate);

public sealed record SeriesPointRow(DateTime Bucket, decimal Avg, decimal Min, decimal Max, int Count);

/// <summary>Chuva por intervalo: incremento do contador de basculadas, relatos recebidos e o último relato com basculada nova.</summary>
public sealed record RainBucketRow(DateTime Bucket, int Tips, int Reports, DateTime LastReportAt, DateTime? LastTipAt);

/// <summary>Média de um sensor (ativo) por intervalo — insumo da fusão de sensores da aba Tempo.</summary>
public sealed record SensorBucketRow(Guid SensorId, string SensorName, string SensorModel, int Type, DateTime Bucket, decimal Avg, int Count);

public sealed record ReadingStatsRow(long Count, decimal? Min, decimal? Max, decimal? Avg, decimal? Last, DateTime? LastAt);

public sealed record MessagingStatsRow(
    long InboxPending, long InboxProcessed, long InboxFailed, long InboxDeadLetter,
    long OutboxPending, long OutboxProcessed, long OutboxDeadLetter,
    DateTime? LastReceivedAt, DateTime? LastProcessedAt);

public sealed record ReadingFilter(Guid? SensorId, int? Type, DateTime? From, DateTime? To, int Page, int PageSize);
