using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Messaging;

namespace SensorClimaCMC.Application.Abstractions.Persistence;

public interface ISensorRepository
{
    Task<Sensor?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Sensor?> GetByNameAsync(string name, CancellationToken ct = default);
    Task<IReadOnlyList<Sensor>> ListAsync(bool activeOnly, CancellationToken ct = default);
    Task<bool> ExistsByNameAsync(string name, Guid? exceptId, CancellationToken ct = default);
    Task AddAsync(Sensor sensor, CancellationToken ct = default);
    /// <summary>Insere ou, se já existir um sensor com o mesmo nome (race), retorna o existente.</summary>
    Task<Sensor> AddOrGetAsync(Sensor sensor, CancellationToken ct = default);
    Task UpdateAsync(Sensor sensor, CancellationToken ct = default);
    Task UpdateLastReadingAtAsync(Guid sensorId, DateTime at, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);
}

public interface IReadingRepository
{
    Task AddAsync(Reading reading, CancellationToken ct = default);
    Task<IReadOnlyList<Reading>> GetLatestBySensorAsync(Guid sensorId, CancellationToken ct = default);
    Task<(IReadOnlyList<ReadingRow> Items, long Total)> GetPagedAsync(ReadingFilter filter, CancellationToken ct = default);
    Task<IReadOnlyList<LatestReadingRow>> GetLatestAsync(Guid? sensorId, bool activeOnly, CancellationToken ct = default);
    Task<IReadOnlyList<SeriesPointRow>> GetSeriesAsync(Guid sensorId, SensorReadingType type, DateTime from, DateTime to, int bucketSeconds, CancellationToken ct = default);
    Task<ReadingStatsRow> GetStatsAsync(Guid sensorId, SensorReadingType type, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>Média por sensor ativo e intervalo dos <paramref name="types"/> (opcionalmente só de um local).</summary>
    Task<IReadOnlyList<SensorBucketRow>> GetBucketsBySensorAsync(IReadOnlyCollection<int> types, DateTime from, DateTime to,
        int bucketSeconds, string? location, CancellationToken ct = default);

    /// <summary>
    /// Basculadas por intervalo (alinhado em <paramref name="origin"/>) a partir do contador acumulado (Type 8):
    /// soma dos incrementos entre relatos consecutivos, usando o último relato anterior a <paramref name="from"/>
    /// como base. Queda do contador = ESP32 zerado → conta o novo valor inteiro.
    /// </summary>
    Task<IReadOnlyList<RainBucketRow>> GetRainSeriesAsync(Guid sensorId, DateTime from, DateTime to, int bucketSeconds,
        DateTime origin, CancellationToken ct = default);
}

public interface IReadingTypeRepository
{
    Task<IReadOnlyList<ReadingTypeInfo>> GetAllAsync(CancellationToken ct = default);
}

public interface IInboxRepository
{
    /// <summary>Grava a mensagem; retorna <c>false</c> se o MessageId já existia (duplicata).</summary>
    Task<bool> TryAddAsync(InboxMessage message, CancellationToken ct = default);
    /// <summary>Bloqueia (FOR UPDATE SKIP LOCKED) a próxima mensagem pendente. Requer transação ativa.</summary>
    Task<InboxMessage?> ClaimNextPendingAsync(DateTime now, CancellationToken ct = default);
    Task<InboxMessage?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task UpdateAsync(InboxMessage message, CancellationToken ct = default);
    Task<IReadOnlyList<InboxMessage>> ListByStatusAsync(IReadOnlyCollection<InboxMessageStatus> statuses, int limit, CancellationToken ct = default);
    Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken ct = default);
}

public interface IOutboxRepository
{
    Task AddAsync(OutboxMessage message, CancellationToken ct = default);
    /// <summary>Bloqueia (FOR UPDATE SKIP LOCKED) um lote de mensagens pendentes. Requer transação ativa.</summary>
    Task<IReadOnlyList<OutboxMessage>> ClaimPendingAsync(int batchSize, DateTime now, CancellationToken ct = default);
    Task UpdateAsync(OutboxMessage message, CancellationToken ct = default);
    Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken ct = default);
}

public interface IMessagingStatsReader
{
    Task<MessagingStatsRow> GetStatsAsync(CancellationToken ct = default);
}
