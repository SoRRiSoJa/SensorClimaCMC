namespace SensorClimaCMC.Web.Components.Gauges;

public enum GaugeLevel { Normal, Warning, Empty }

internal static class GaugeMath
{
    public static double Fraction(decimal value, decimal min, decimal max) =>
        max <= min ? 0 : Math.Clamp((double)((value - min) / (max - min)), 0, 1);

    public static GaugeLevel Level(decimal? value, decimal? warnLow, decimal? warnHigh) =>
        value is null ? GaugeLevel.Empty
        : (warnLow is { } lo && value < lo) || (warnHigh is { } hi && value > hi) ? GaugeLevel.Warning
        : GaugeLevel.Normal;

    /// <summary>Ponto no círculo (graus, sentido horário a partir do eixo +x, coordenadas SVG).</summary>
    public static (double X, double Y) Point(double cx, double cy, double r, double degrees)
    {
        var rad = degrees * Math.PI / 180;
        return (cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
    }

    public static string Arc(double cx, double cy, double r, double startDeg, double endDeg)
    {
        if (endDeg - startDeg < 0.01) endDeg = startDeg + 0.01;
        var (x1, y1) = Point(cx, cy, r, startDeg);
        var (x2, y2) = Point(cx, cy, r, endDeg);
        var large = endDeg - startDeg > 180 ? 1 : 0;
        return $"M {Services.Svg.F(x1)} {Services.Svg.F(y1)} A {Services.Svg.F(r)} {Services.Svg.F(r)} 0 {large} 1 {Services.Svg.F(x2)} {Services.Svg.F(y2)}";
    }

    /// <summary>Marcas "redondas" (1, 2, 5 × 10ⁿ) entre min e max.</summary>
    public static IReadOnlyList<decimal> NiceTicks(decimal min, decimal max, int target = 5)
    {
        if (max <= min) return [min];
        var raw = (double)(max - min) / Math.Max(1, target - 1);
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 2.5, 5, 10 }.Select(m => m * magnitude).First(s => s >= raw);
        var first = Math.Ceiling((double)min / step) * step;
        var ticks = new List<decimal>();
        for (var v = first; v <= (double)max + step * 1e-9; v += step) ticks.Add((decimal)Math.Round(v, 6));
        return ticks;
    }
}
