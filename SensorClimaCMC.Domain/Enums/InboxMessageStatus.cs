namespace SensorClimaCMC.Domain.Enums;

public enum InboxMessageStatus
{
    /// <summary>Aguardando processamento (ou nova tentativa).</summary>
    Pending = 0,
    Processed = 1,
    /// <summary>Mensagem inválida (erro de negócio) — não é reprocessada automaticamente.</summary>
    Failed = 2,
    /// <summary>Excedeu o número máximo de tentativas por falhas transitórias.</summary>
    DeadLetter = 3
}

public enum OutboxMessageStatus
{
    Pending = 0,
    Processed = 1,
    DeadLetter = 2
}
