using SensorClimaCMC.Application;
using SensorClimaCMC.Infrastructure;
using SensorClimaCMC.Infrastructure.Persistence.Migrations;
using SensorClimaCMC.Worker.Services;
using Serilog;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.Services.AddSerilog((services, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "SensorClimaCMC.Worker"));

    builder.Services
        .AddApplication()
        .AddInfrastructure(builder.Configuration);

    // Sinais thread-safe compartilhados entre os loops → Singleton
    builder.Services.AddSingleton<InboxSignal>();
    builder.Services.AddSingleton<OutboxSignal>();

    builder.Services.AddHostedService<MqttIngestConsumer>();
    builder.Services.AddHostedService<InboxProcessingService>();
    builder.Services.AddHostedService<OutboxPublishingService>();
    builder.Services.AddHostedService<MessagingCleanupService>();

    var host = builder.Build();
    await host.Services.MigrateDatabaseAsync();
    await host.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Worker encerrado inesperadamente");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
return 0;
