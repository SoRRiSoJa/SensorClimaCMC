using System.Globalization;
using Microsoft.Extensions.Options;
using SensorClimaCMC.Web.Components;
using SensorClimaCMC.Web.Services;
using Serilog;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddSerilog((services, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "SensorClimaCMC.Web"));

    // Números e datas no padrão brasileiro
    CultureInfo.DefaultThreadCurrentCulture = Display.Culture;
    CultureInfo.DefaultThreadCurrentUICulture = Display.Culture;

    builder.Services.AddOptions<ApiOptions>().BindConfiguration(ApiOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
    builder.Services.AddOptions<DisplayOptions>().BindConfiguration(DisplayOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

    // HttpClient tipado (o handler é reciclado pelo IHttpClientFactory)
    builder.Services.AddHttpClient<SensorClimaApiClient>((sp, http) =>
    {
        http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<ApiOptions>>().Value.BaseUrl.TrimEnd('/') + "/");
        http.Timeout = TimeSpan.FromSeconds(15);
    });

    // Display: imutável → Singleton. RealtimeFeed: uma conexão SignalR compartilhada → Singleton + hosted service
    builder.Services.AddSingleton<Display>();
    builder.Services.AddSingleton<RealtimeFeed>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<RealtimeFeed>());

    builder.Services.AddRazorComponents()
        .AddInteractiveServerComponents();

    var app = builder.Build();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Error", createScopeForErrors: true);
    }
    app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
    app.UseSerilogRequestLogging();
    app.UseAntiforgery();

    app.MapStaticAssets();
    app.MapRazorComponents<App>()
        .AddInteractiveServerRenderMode();
    app.MapGet("/health/live", () => Results.Ok("ok"));

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Web encerrado inesperadamente");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
return 0;
