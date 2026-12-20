namespace SensorClimaCMC.Application.Abstractions.Persistence;

/// <summary>Unidade de trabalho (scoped): uma conexão e, opcionalmente, uma transação compartilhada pelos repositórios.</summary>
public interface IUnitOfWork
{
    bool HasActiveTransaction { get; }
    Task BeginTransactionAsync(CancellationToken ct = default);
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
