using System.ComponentModel.DataAnnotations;

namespace SensorClimaCMC.Infrastructure.Options;

/// <summary>Seção <c>Database</c>. A connection string vem de <c>ConnectionStrings:Postgres</c>.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public const string ConnectionStringName = "Postgres";

    /// <summary>Aplica os scripts embarcados (database/Tabelas_novo.sql + migrations) na subida.</summary>
    public bool ApplyMigrationsOnStartup { get; set; } = true;

    [Range(1, 120)] public int StartupConnectRetries { get; set; } = 30;
    [Range(1, 600)] public int CommandTimeoutSeconds { get; set; } = 30;
}
