using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SensorClimaCMC.Application.Abstractions.External;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Features.Weather;
using SensorClimaCMC.Application.Options;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Infrastructure.External.Gibs;
using SensorClimaCMC.Infrastructure.External.OpenMeteo;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace SensorClimaCMC.Tests.Application;

public class WeatherTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0, true, "Céu limpo", "clear")]
    [InlineData(0, false, "Céu limpo", "clear-night")]
    [InlineData(2, true, "Parcialmente nublado", "partly")]
    [InlineData(63, true, "Chuva moderada", "rain")]
    [InlineData(95, true, "Trovoadas", "storm")]
    [InlineData(42, true, "Código 42", "cloudy")]
    public void Codigo_WMO_vira_texto_e_icone(int code, bool day, string text, string icon) =>
        WmoWeatherCode.Describe(code, day).ShouldBe((text, icon));

    [Fact]
    public void DescribeDomains_do_GIBS_expande_intervalos_e_instantes()
    {
        const string xml = "<Domains><DimensionDomain><Domain>2026-12-21T12:00:00Z/2026-12-21T12:30:00Z/PT10M," +
                           "2026-12-21T13:10:00Z,2026-12-21T09:00:00Z/2026-12-21T09:10:00Z/PT10M</Domain></DimensionDomain></Domains>";

        var frames = GibsSatelliteProvider.ParseDomains(xml, new DateTime(2026, 12, 21, 12, 5, 0, DateTimeKind.Utc), Now);

        frames.Select(f => f.ToString("HH:mm")).ShouldBe(["12:10", "12:20", "12:30", "13:10"]);
        frames.ShouldAllBe(f => f.Kind == DateTimeKind.Utc);
    }

    [Fact]
    public void Resposta_do_Open_Meteo_tem_horario_local_convertido_para_UTC()
    {
        var response = new OpenMeteoResponse(-23.5, -46.6, 758, -10800,
            new OpenMeteoCurrent("2026-12-21T12:15", 24.9m, 83m, 3, 90, 1, 1016.2m, 0m),
            new OpenMeteoDaily(["2026-12-21", "2026-12-22"], [61, null], [32.1m, 34.3m], [20.3m, 21.7m], [98, 47], [0.8m, 0.2m]));

        var data = OpenMeteoForecastProvider.Map(response, Now);

        data.Current.ObservedAtUtc.ShouldBe(new DateTime(2026, 12, 21, 15, 15, 0, DateTimeKind.Utc));
        data.Current.WeatherCode.ShouldBe(3);
        data.Elevation.ShouldBe(758);
        data.Daily.Count.ShouldBe(2);
        data.Daily[0].ShouldBe(new ForecastDay(new DateOnly(2026, 12, 21), 61, 32.1m, 20.3m, 98, 0.8m));
        data.Daily[1].WeatherCode.ShouldBe(0); // código ausente
    }

    private static OpenMeteoResponse SampleResponse() =>
        new(-23.5, -46.6, 758, -10800, new OpenMeteoCurrent("2026-12-21T12:15", 24.9m, 83m, 0, 4, 1, 1016m, 0m), null);

    [Fact]
    public async Task Previsao_em_cache_e_servida_como_desatualizada_quando_a_fonte_cai()
    {
        var api = Substitute.For<IOpenMeteoApi>();
        api.GetForecastAsync(default!, default!, default!, default!, default!, default, Ct)
            .ReturnsForAnyArgs(SampleResponse(), SampleResponse());
        var cache = new MemoryCache(new MemoryCacheOptions());
        var provider = new OpenMeteoForecastProvider(api, cache, MsOptions.Create(new WeatherOptions()), new FakeTimeProvider(Now),
            NullLogger<OpenMeteoForecastProvider>.Instance);

        (await provider.GetForecastAsync(Ct))!.Stale.ShouldBeFalse();
        await provider.GetForecastAsync(Ct); // cópia fresca: não chama de novo
        await api.ReceivedWithAnyArgs(1).GetForecastAsync(default!, default!, default!, default!, default!, default, Ct);

        cache.Remove("weather:forecast:fresh"); // expirou
        api.GetForecastAsync(default!, default!, default!, default!, default!, default, Ct)
            .ThrowsAsyncForAnyArgs(new HttpRequestException("fora do ar"));

        var fallback = await provider.GetForecastAsync(Ct);
        fallback.ShouldNotBeNull();
        fallback.Stale.ShouldBeTrue();
    }

    [Fact]
    public async Task Sem_fonte_e_sem_cache_a_previsao_e_503()
    {
        var forecast = Substitute.For<IWeatherForecastProvider>();
        forecast.GetForecastAsync(Arg.Any<CancellationToken>()).Returns((ForecastData?)null);
        var handler = new GetWeatherForecastQueryHandler(forecast, MsOptions.Create(new WeatherOptions()));

        var result = await handler.Handle(new GetWeatherForecastQuery(), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Unavailable);
    }

    [Fact]
    public async Task Serie_combina_sensores_por_intervalo_e_calcula_o_ponto_de_orvalho()
    {
        var bme = Guid.NewGuid();
        var hdc = Guid.NewGuid();
        var b1 = Now.AddMinutes(-20);
        var b2 = Now.AddMinutes(-10);
        var repo = Substitute.For<IReadingRepository>();
        repo.GetBucketsBySensorAsync(default!, default, default, default, default, Ct).ReturnsForAnyArgs(
        [
            new SensorBucketRow(bme, "BME280 - A", "BME280", 1, b1, 20m, 10),
            new SensorBucketRow(hdc, "HDC1080 - A", "HDC1080", 1, b1, 21m, 10),
            new SensorBucketRow(bme, "BME280 - A", "BME280", 2, b1, 60m, 10),
            new SensorBucketRow(hdc, "HDC1080 - A", "HDC1080", 1, b2, 22m, 10) // só temperatura: sem orvalho
        ]);
        var handler = new GetWeatherSeriesQueryHandler(repo, Substitute.For<IWeatherForecastProvider>(),
            MsOptions.Create(new WeatherOptions()), new FakeTimeProvider(Now));

        var result = await handler.Handle(new GetWeatherSeriesQuery("temperature,dewpoint", Now.AddHours(-1), Now, 600), Ct);

        var temperature = result.Value.Single(s => s.Quantity == "temperature");
        temperature.Unit.ShouldBe("°C");
        temperature.Points.Select(p => p.Value).ShouldBe([20.86m, 22m]);
        temperature.Points[0].Sensors.ShouldBe(2);
        var dew = result.Value.Single(s => s.Quantity == "dewpoint");
        dew.Points.Count.ShouldBe(1);
        dew.Points[0].Value.ShouldBe(12.9m, 0.2m);
        await repo.Received(1).GetBucketsBySensorAsync(Arg.Is<IReadOnlyCollection<int>>(t => t.Order().SequenceEqual(new[] { 1, 2 })),
            Arg.Any<DateTime>(), Arg.Any<DateTime>(), 600, null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("temperature,wind", true)]
    [InlineData("", true)]
    [InlineData("Temperature, dew_point ,HEATINDEX", false)]
    public void Validador_aceita_somente_grandezas_conhecidas(string quantities, bool invalid) =>
        new GetWeatherSeriesQueryValidator().Validate(new GetWeatherSeriesQuery(quantities, null, null, null)).IsValid.ShouldBe(!invalid);
}
