using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Refit;
using SensorClimaCMC.Application.Abstractions.External;
using SensorClimaCMC.Application.Abstractions.Messaging;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Options;
using SensorClimaCMC.Infrastructure.External;
using SensorClimaCMC.Infrastructure.External.Gibs;
using SensorClimaCMC.Infrastructure.External.OpenMeteo;
using SensorClimaCMC.Infrastructure.Messaging;
using SensorClimaCMC.Infrastructure.Options;
using SensorClimaCMC.Infrastructure.Persistence;
using SensorClimaCMC.Infrastructure.Persistence.Migrations;
using SensorClimaCMC.Infrastructure.Persistence.Repositories;

namespace SensorClimaCMC.Infrastructure;

public static class DependencyInjection
{
    private const string SecretsHint =
        "Em desenvolvimento rode ./sensorclima.sh dev (grava os user secrets 'sensorclima-cmc'); " +
        "em container, defina as variáveis no .env.";

    private static bool IsPlaceholder(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Equals("change-me", StringComparison.OrdinalIgnoreCase);

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // ---- Options (validadas na subida) ----
        services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RabbitMqOptions>().BindConfiguration(RabbitMqOptions.SectionName).ValidateDataAnnotations()
            .Validate(o => !IsPlaceholder(o.Password), $"RabbitMq:Password não configurada. {SecretsHint}")
            .ValidateOnStart();
        services.AddOptions<MessagingOptions>().BindConfiguration(MessagingOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        // ---- PostgreSQL ----
        var connectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{DatabaseOptions.ConnectionStringName} não configurada. {SecretsHint}");
        if (connectionString.Contains("change-me", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"ConnectionStrings:{DatabaseOptions.ConnectionStringName} ainda tem a senha de exemplo. {SecretsHint}");

        // NpgsqlDataSource: thread-safe, gerencia o pool → Singleton
        services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString) { Name = "SensorClimaCMC" }.Build());

        // Sessão/UoW por escopo (requisição HTTP ou iteração do worker)
        services.AddScoped<DbSession>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<DbSession>());

        services.AddScoped<ISensorRepository, SensorRepository>();
        services.AddScoped<IReadingRepository, ReadingRepository>();
        services.AddScoped<IReadingTypeRepository, ReadingTypeRepository>();
        services.AddScoped<IInboxRepository, InboxRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IMessagingStatsReader, MessagingStatsReader>();

        services.AddSingleton<DatabaseMigrator>();

        // ---- Fontes externas da aba Tempo (Refit + resiliência padrão: retry, timeout, circuit breaker) ----
        services.AddOptions<WeatherOptions>().BindConfiguration(WeatherOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddMemoryCache();
        services.AddRefitGeneratedClient<IOpenMeteoApi>(ExternalJsonContext.Default)
            .ConfigureHttpClient((sp, http) => http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<WeatherOptions>>().Value.OpenMeteoBaseUrl))
            .AddStandardResilienceHandler();
        services.AddRefitGeneratedClient<IGibsApi>(ExternalJsonContext.Default)
            .ConfigureHttpClient((sp, http) => http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<WeatherOptions>>().Value.GibsBaseUrl))
            .AddStandardResilienceHandler();
        services.AddSingleton<IWeatherForecastProvider, OpenMeteoForecastProvider>();
        services.AddSingleton<ISatelliteImageryProvider, GibsSatelliteProvider>();

        // ---- RabbitMQ ----
        services.AddSingleton<IRabbitMqConnectionProvider, RabbitMqConnectionProvider>();
        services.AddSingleton<IIntegrationEventPublisher, RabbitMqEventPublisher>();

        return services;
    }
}
