namespace SensorClimaCMC.API.Infrastructure;

/// <summary>Seção <c>Cors</c>: origens autorizadas (o Web chama a API e o hub SignalR).</summary>
public sealed class ApiCorsOptions
{
    public const string SectionName = "Cors";
    public const string PolicyName = "web";

    public string[] AllowedOrigins { get; set; } = [];
}
