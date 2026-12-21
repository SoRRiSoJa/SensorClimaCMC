using System.Globalization;
using Microsoft.Extensions.Options;

namespace SensorClimaCMC.Web.Services;

/// <summary>Formatação pt-BR de números/datas e conversão UTC → fuso configurado.</summary>
public sealed class Display(IOptions<DisplayOptions> options)
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly TimeZoneInfo _zone = ResolveZone(options.Value.TimeZone);

    public TimeSpan StaleAfter { get; } = TimeSpan.FromSeconds(options.Value.StaleAfterSeconds);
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
