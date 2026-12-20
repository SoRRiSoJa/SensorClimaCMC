using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi;
using SensorClimaCMC.API.HealthChecks;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.API.Middleware;
using SensorClimaCMC.API.Realtime;
using SensorClimaCMC.Application;
using SensorClimaCMC.Contracts.Realtime;
using SensorClimaCMC.Infrastructure;
using SensorClimaCMC.Infrastructure.Persistence.Migrations;
using Serilog;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddSerilog((services, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "SensorClimaCMC.API"));

    // ---- Camadas ----
    builder.Services
        .AddApplication()
        .AddInfrastructure(builder.Configuration);

    // ---- Web API ----
    builder.Services.AddControllers()
        .AddJsonOptions(o => o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never);
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Sensor Clima CMC API",
            Version = "v1",
            Description = "Central de Monitoramento e Controle — leituras dos sensores BME280, HDC1080 e CCS811 (ESP32 RemoteSensor). " +
                          $"Tempo real via SignalR em {RealtimeContract.HubPath} (evento '{RealtimeContract.ReadingRegistered}')."
        });
        var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
        if (File.Exists(xml)) c.IncludeXmlComments(xml);
    });

    // ---- Tempo real ----
    builder.Services.AddSignalR();
    builder.Services.AddHostedService<ReadingEventsSubscriber>();

    // ---- CORS ----
    var cors = builder.Configuration.GetSection(ApiCorsOptions.SectionName).Get<ApiCorsOptions>() ?? new ApiCorsOptions();
    builder.Services.AddCors(o => o.AddPolicy(ApiCorsOptions.PolicyName, p =>
    {
        if (cors.AllowedOrigins.Length > 0) p.WithOrigins(cors.AllowedOrigins).AllowCredentials();
        else p.SetIsOriginAllowed(_ => false);
        p.AllowAnyHeader().AllowAnyMethod();
    }));

    // ---- Health checks ----
    builder.Services.AddHealthChecks()
        .AddCheck<PostgresHealthCheck>("postgres", tags: ["ready"])
        .AddCheck<RabbitMqHealthCheck>("rabbitmq", tags: ["ready"]);

    var app = builder.Build();

    await app.Services.MigrateDatabaseAsync();

    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseExceptionHandler();
    app.UseSerilogRequestLogging();

    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Sensor Clima CMC API v1");
        c.DocumentTitle = "Sensor Clima CMC API";
    });

    app.UseCors(ApiCorsOptions.PolicyName);

    app.MapControllers();
    app.MapHub<ReadingsHub>(RealtimeContract.HubPath);
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = async (ctx, report) =>
        {
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsJsonAsync(new
            {
                status = report.Status.ToString(),
                checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString(), e.Value.Description })
            });
        }
    });
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "API encerrada inesperadamente");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
return 0;

/// <summary>Exposto para testes de integração (WebApplicationFactory).</summary>
public partial class Program;
