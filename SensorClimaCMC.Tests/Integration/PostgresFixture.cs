using SensorClimaCMC.Application.Abstractions.External;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using NSubstitute;
using SensorClimaCMC.Application;
using SensorClimaCMC.Application.Abstractions.Messaging;
using SensorClimaCMC.Infrastructure;
using SensorClimaCMC.Infrastructure.Persistence.Migrations;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(SensorClimaCMC.Tests.Integration.PostgresFixture))]

namespace SensorClimaCMC.Tests.Integration;

/// <summary>
/// PostgreSQL 19 real (Testcontainers) com o schema aplicado pelo <see cref="DatabaseMigrator"/>.
/// Um container por execução; cada teste usa nomes de sensor próprios para não colidir.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:19")
        .WithDatabase("sensorclima").WithUsername("sensorclima").WithPassword("sensorclima_test")
        .Build();

    public IServiceProvider Services { get; private set; } = null!;
    public IIntegrationEventPublisher Publisher { get; } = Substitute.For<IIntegrationEventPublisher>();
    public IWeatherForecastProvider Forecast { get; } = Substitute.For<IWeatherForecastProvider>();
    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = ConnectionString,
            ["RabbitMq:Password"] = "unused",
            ["Messaging:MaxAttempts"] = "3"
        }).Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config);
        services.Replace(ServiceDescriptor.Singleton(Publisher));
        // Aba Tempo: nada de rede nos testes (a previsão só é usada para a altitude da estação)
        services.Replace(ServiceDescriptor.Singleton(Forecast));
        Services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        await Services.MigrateDatabaseAsync();
    }

    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public Task<TResponse> SendAsync<TResponse>(IRequest<TResponse> request) =>
        InScopeAsync(sp => sp.GetRequiredService<ISender>().Send(request, TestContext.Current.CancellationToken));

    public async Task<T?> ScalarAsync<T>(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        var result = await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return result is null or DBNull ? default : (T)result;
    }

    public async ValueTask DisposeAsync()
    {
        if (Services is IAsyncDisposable d) await d.DisposeAsync();
        await _container.DisposeAsync();
    }
}
