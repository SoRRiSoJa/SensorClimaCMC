namespace SensorClimaCMC.Domain.Entities;

/// <summary>Catálogo (tabela ReadingTypes): unidade, casas decimais e faixas para os mostradores.</summary>
public sealed class ReadingTypeInfo
{
    public int Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public int Decimals { get; init; }
    public decimal ScaleMin { get; init; }
    public decimal ScaleMax { get; init; }
    public decimal? WarningLow { get; init; }
    public decimal? WarningHigh { get; init; }
}
