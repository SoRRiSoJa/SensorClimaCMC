namespace SensorClimaCMC.Contracts.Rain;

/// <summary>
/// Chuva num intervalo. <see cref="Reports"/> = quantas vezes o pluviômetro reportou o contador no intervalo:
/// zero relatos ≠ zero chuva (o intervalo nem aparece na lista quando não houve relato).
/// </summary>
public sealed record RainPointDto(DateTime Bucket, decimal Mm, int Tips, int Reports);

/// <summary>Série de chuva de um pluviômetro (mm por intervalo) com totais e intensidade recente.</summary>
/// <param name="MmPerTip">Calibração aplicada (mm por basculada).</param>
/// <param name="RateMmPerHour">Intensidade nos últimos 15 minutos antes de <paramref name="To"/>, em mm/h.</param>
/// <param name="LastTipAt">Último relato que trouxe basculada nova, dentro do período.</param>
/// <param name="LastReportAt">Último relato do pluviômetro (com ou sem chuva), dentro do período.</param>
public sealed record RainSeriesDto(
    Guid SensorId,
    DateTime From,
    DateTime To,
    int BucketSeconds,
    decimal MmPerTip,
    decimal TotalMm,
    int TotalTips,
    decimal RateMmPerHour,
    DateTime? LastTipAt,
    DateTime? LastReportAt,
    IReadOnlyList<RainPointDto> Points);
