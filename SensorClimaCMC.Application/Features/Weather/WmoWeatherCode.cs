namespace SensorClimaCMC.Application.Features.Weather;

/// <summary>Código de tempo WMO (tabela 4677 resumida, usada pelo Open-Meteo) → texto em português e ícone.</summary>
public static class WmoWeatherCode
{
    public static (string Condition, string Icon) Describe(int code, bool isDay = true)
    {
        var (text, icon) = code switch
        {
            0 => ("Céu limpo", "clear"),
            1 => ("Predomínio de sol", "partly"),
            2 => ("Parcialmente nublado", "partly"),
            3 => ("Nublado", "cloudy"),
            45 or 48 => ("Nevoeiro", "fog"),
            51 or 53 or 55 => ("Garoa", "drizzle"),
            56 or 57 => ("Garoa congelante", "drizzle"),
            61 => ("Chuva fraca", "rain"),
            63 => ("Chuva moderada", "rain"),
            65 => ("Chuva forte", "rain"),
            66 or 67 => ("Chuva congelante", "rain"),
            71 or 73 or 75 or 77 => ("Neve", "snow"),
            80 => ("Pancadas de chuva fracas", "showers"),
            81 => ("Pancadas de chuva", "showers"),
            82 => ("Pancadas de chuva fortes", "showers"),
            85 or 86 => ("Pancadas de neve", "snow"),
            95 => ("Trovoadas", "storm"),
            96 or 99 => ("Trovoadas com granizo", "storm"),
            _ => ($"Código {code}", "cloudy")
        };
        if (!isDay && icon is "clear" or "partly") icon += "-night";
        if (!isDay && code == 1) text = "Predomínio de céu limpo";
        return (text, icon);
    }
}
