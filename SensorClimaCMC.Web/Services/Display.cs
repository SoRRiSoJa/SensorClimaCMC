using System.Globalization;
using Microsoft.Extensions.Options;

namespace SensorClimaCMC.Web.Services;

/// <summary>Formatação pt-BR de números/datas e conversão UTC → fuso configurado.</summary>
public sealed class Display(IOptions<DisplayOptions> options)
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly TimeZoneInfo _zone = ResolveZone(options.Value.TimeZone);

    public TimeSpan StaleAfter { get; } = TimeSpan.FromSeconds(options.Value.StaleAfterSeconds);

    /// <summary>O pluviômetro só reporta quando bascula ou a cada ~60 s (heartbeat): tolerância maior.</summary>
    public TimeSpan StaleAfterFor(string model) =>
        model == RainGaugeModel ? TimeSpan.FromSeconds(Math.Max(options.Value.StaleAfterSeconds, 180)) : StaleAfter;

    public const string RainGaugeModel = "RainGauge";

    /// <summary>Nome exibido do modelo ("RainGauge" → "Pluviômetro").</summary>
    public static string ModelName(string model) => model == RainGaugeModel ? "Pluviômetro" : model;

    /// <summary>Meia-noite local (fuso de exibição) do dia de <paramref name="utc"/>, em UTC.</summary>
    public DateTime LocalMidnightUtc(DateTime utc) => ToUtc(Local(utc).Date);
    public int SparklineMinutes { get; } = options.Value.SparklineMinutes;

    public DateTime Local(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc.ToUniversalTime(), DateTimeKind.Utc), _zone);

    public string Time(DateTime utc) => Local(utc).ToString("HH:mm:ss", Culture);
    public string DateTimeShort(DateTime utc) => Local(utc).ToString("dd/MM HH:mm:ss", Culture);
    public string DateTimeFull(DateTime utc) => Local(utc).ToString("dd/MM/yyyy HH:mm:ss", Culture);

    public static string Number(decimal? value, int decimals) =>
        value is null ? "—" : value.Value.ToString("N" + decimals, Culture);

    /// <summary>Leitura qualitativa do eCO2 (ppm) para os resumos.</summary>
    public static string AirQuality(decimal eco2) => eco2 switch
    {
        < 800 => "ar bom",
        < 1000 => "ar aceitável",
        < 1500 => "convém ventilar",
        _ => "ventilar agora"
    };

    /// <summary>Milímetros de chuva: 2 casas abaixo de 10 mm (a basculada é ~0,25 mm), 1 casa acima.</summary>
    public static string Mm(decimal? value) => value is null ? "—" : Number(value, Math.Abs(value.Value) < 10 ? 2 : 1);

    /// <summary>Classificação usual da intensidade de chuva (mm/h).</summary>
    public static string RainIntensity(decimal mmPerHour) => mmPerHour switch
    {
        <= 0 => "sem chuva",
        < 2.5m => "chuva fraca",
        < 10m => "chuva moderada",
        < 50m => "chuva forte",
        _ => "chuva muito forte"
    };

    /// <summary>"há 5 s", "há 3 min"… para a idade da última leitura.</summary>
    public static string Age(DateTime utc, DateTime nowUtc)
    {
        var age = nowUtc - utc.ToUniversalTime();
        if (age < TimeSpan.FromSeconds(2)) return "agora";
        if (age < TimeSpan.FromMinutes(1)) return $"há {(int)age.TotalSeconds} s";
        if (age < TimeSpan.FromHours(1)) return $"há {(int)age.TotalMinutes} min";
        if (age < TimeSpan.FromDays(1)) return $"há {(int)age.TotalHours} h";
        return $"há {(int)age.TotalDays} d";
    }

    /// <summary>Converte "yyyy-MM-ddTHH:mm" (input datetime-local, no fuso de exibição) para UTC.</summary>
    public DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), _zone);

    private static TimeZoneInfo ResolveZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }
}

/// <summary>Formatação invariável para atributos SVG (ponto decimal sempre).</summary>
public static class Svg
{
    public static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    public static string F(decimal value) => F((double)value);
}
