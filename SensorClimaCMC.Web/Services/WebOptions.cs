using System.ComponentModel.DataAnnotations;

namespace SensorClimaCMC.Web.Services;

/// <summary>Seção <c>Api</c>: onde o Web encontra a API (chamadas feitas pelo servidor Blazor).</summary>
public sealed class ApiOptions
{
    public const string SectionName = "Api";

    [Required, Url] public string BaseUrl { get; set; } = "http://localhost:5080";
}

/// <summary>Seção <c>Display</c>: preferências de exibição.</summary>
public sealed class DisplayOptions
{
    public const string SectionName = "Display";

    /// <summary>Fuso para exibir horários (IANA). As datas trafegam em UTC.</summary>
    public string TimeZone { get; set; } = "America/Sao_Paulo";
    /// <summary>Após quantos segundos sem leitura um sensor é considerado desatualizado.</summary>
    [Range(5, 86_400)] public int StaleAfterSeconds { get; set; } = 30;
    /// <summary>Minutos de histórico nas mini-séries do painel.</summary>
    [Range(1, 120)] public int SparklineMinutes { get; set; } = 15;
}
