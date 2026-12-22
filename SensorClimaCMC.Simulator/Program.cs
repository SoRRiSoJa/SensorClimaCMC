// =====================================================================================
// Sensor Clima CMC — Simulador do firmware RemoteSensor (ESP32)
// Publica via MQTT exatamente como o firmware: tópico {base_topic}/{type} e payload
// {"Description":"BME280 - ESCRITORIO","Type":1,"Value":25.45} (pressão em Pa, como o BME280).
//
// Configuração por variáveis de ambiente (ou --chave=valor):
//   MQTT_HOST (localhost) MQTT_PORT (1883) MQTT_USER (admin) MQTT_PASS (obrigatória)
//   Sem variável, usa os user secrets "sensorclima-cmc" (RabbitMq:UserName, RabbitMq:Password,
//   RabbitMq:MqttPort) — configurados por ./sensorclima.sh dev
//   BASE_TOPIC (sensors/readings) INTERVAL_MS (2000) LOCATION (ESCRITORIO)
//   INVALID_EVERY (0 = nunca; N = envia uma mensagem inválida a cada N ciclos, para testar a Inbox)
//   CYCLES (0 = infinito)
//   ELEVATION_M (0) — altitude da estação simulada: a pressão publicada é a DA ESTAÇÃO (como o BME280 real mede),
//   reduzida a partir de ~1013 hPa ao nível do mar; a altitude publicada acompanha.
//   RAIN (true) — pluviômetro "PLUVIOMETRO - {LOCATION}", Type 8: total acumulado de basculadas, publicado como o
//   firmware (quando muda ou a cada RAIN_HEARTBEAT_CYCLES ciclos). RAIN_START_CHANCE (0.004 por ciclo) controla as pancadas.
// =====================================================================================
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using MQTTnet;
using MQTTnet.Protocol;

var settings = Settings.Load(args);
var cts = new CancellationTokenSource(); // não descartado: ProcessExit pode disparar depois do fim do Main
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
AppDomain.CurrentDomain.ProcessExit += (_, _) => { if (!cts.IsCancellationRequested) cts.Cancel(); };

var factory = new MqttClientFactory();
using var client = factory.CreateMqttClient();
var clientOptions = new MqttClientOptionsBuilder()
    .WithTcpServer(settings.Host, settings.Port)
    .WithCredentials(settings.User, settings.Password)
    .WithClientId($"ESP32-SIM-{Random.Shared.Next(0xffff):x4}")
    .WithCleanSession()
    .WithProtocolVersion(MQTTnet.Formatter.MqttProtocolVersion.V311) // mesmo protocolo do PubSubClient
    .Build();

var model = new WeatherModel(settings.ElevationMeters);
var rain = new RainGaugeModel(settings.RainStartChance);
var lastRainPublished = -1L;
var cycle = 0;
Console.WriteLine($"Simulador → mqtt://{settings.Host}:{settings.Port}/{settings.BaseTopic}/{{type}} a cada {settings.IntervalMs} ms");

while (!cts.IsCancellationRequested && (settings.Cycles == 0 || cycle < settings.Cycles))
{
    try
    {
        if (!client.IsConnected)
        {
            await client.ConnectAsync(clientOptions, cts.Token);
            Console.WriteLine("✓ Conectado ao broker MQTT");
        }

        cycle++;
        var s = model.Next();
        var location = settings.Location;
        var readings = new (string Description, int Type, double Value)[]
        {
            ($"BME280 - {location}", 1, s.Temperature),
            ($"BME280 - {location}", 2, s.Humidity),
            ($"BME280 - {location}", 3, s.PressurePa),
            ($"BME280 - {location}", 4, s.Altitude),
            ($"HDC1080 - {location}", 1, s.Temperature - 0.4),
            ($"HDC1080 - {location}", 2, s.Humidity + 1.8),
            ($"CCS811 - {location}", 6, s.ECO2),
            ($"CCS811 - {location}", 7, s.ETVOC)
        };

        foreach (var (description, type, value) in readings)
        {
            // Igual ao firmware: serialized(String(value, 2)) → número com 2 casas
            var payload = $"{{\"Description\":{JsonSerializer.Serialize(description)},\"Type\":{type},\"Value\":{value.ToString("F2", CultureInfo.InvariantCulture)}}}";
            await PublishAsync($"{settings.BaseTopic}/{type}", payload);
            await Task.Delay(100, cts.Token); // o firmware espera 100 ms entre publicações
        }

        if (settings.Rain)
        {
            var tips = rain.Next(TimeSpan.FromMilliseconds(settings.IntervalMs));
            if (tips != lastRainPublished || cycle % settings.RainHeartbeatCycles == 0)
            {
                await PublishAsync($"{settings.BaseTopic}/8",
                    $"{{\"Description\":{JsonSerializer.Serialize($"PLUVIOMETRO - {location}")},\"Type\":8,\"Value\":{tips}}}");
                lastRainPublished = tips;
            }
        }

        if (settings.InvalidEvery > 0 && cycle % settings.InvalidEvery == 0)
        {
            await PublishAsync($"{settings.BaseTopic}/1", "{\"Description\":\"BME280 - " + location + "\",\"Type\":1,\"Value\":nan}");
            Console.WriteLine("⚠ mensagem inválida enviada (teste de rejeição)");
        }

        Console.WriteLine($"#{cycle} {s.Temperature:F2}°C {s.Humidity:F1}% {s.PressurePa / 100:F1}hPa eCO2 {s.ECO2:F0}ppm eTVOC {s.ETVOC:F0}ppb" +
                          (settings.Rain ? $" chuva {rain.IntensityMmPerHour:F1} mm/h ({rain.TotalTips} basculadas)" : ""));
        await Task.Delay(settings.IntervalMs, cts.Token);
    }
    catch (OperationCanceledException) when (cts.IsCancellationRequested)
    {
        break;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"✗ {ex.GetType().Name}: {ex.Message} — nova tentativa em 5 s");
        try { await Task.Delay(5000, cts.Token); } catch (OperationCanceledException) { break; }
    }
}

if (client.IsConnected) await client.DisconnectAsync();
return;

async Task PublishAsync(string topic, string payload)
{
    var message = new MqttApplicationMessageBuilder()
        .WithTopic(topic)
        .WithPayload(payload)
        .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtMostOnce) // PubSubClient publica QoS 0
        .Build();
    await client.PublishAsync(message, cts.Token);
}

internal sealed record Settings(string Host, int Port, string User, string Password, string BaseTopic, int IntervalMs,
    string Location, int InvalidEvery, int Cycles, bool Rain, double RainStartChance, int RainHeartbeatCycles,
    double ElevationMeters)
{
    public static Settings Load(string[] args)
    {
        var cli = args.Where(a => a.StartsWith("--", StringComparison.Ordinal) && a.Contains('='))
            .Select(a => a[2..].Split('=', 2))
            .ToDictionary(p => p[0].Replace('-', '_').ToUpperInvariant(), p => p[1]);

        var secrets = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Settings).Assembly, optional: true).Build();
        var fromSecrets = new Dictionary<string, string?>
        {
            ["MQTT_USER"] = secrets["RabbitMq:UserName"],
            ["MQTT_PASS"] = secrets["RabbitMq:Password"],
            ["MQTT_PORT"] = secrets["RabbitMq:MqttPort"]
        };

        string Get(string key, string fallback) =>
            cli.TryGetValue(key, out var v) ? v
            : Environment.GetEnvironmentVariable(key) is { Length: > 0 } e ? e
            : fromSecrets.GetValueOrDefault(key) is { Length: > 0 } s ? s
            : fallback;

        var password = Get("MQTT_PASS", "");
        if (password.Length == 0)
            throw new InvalidOperationException(
                "Senha MQTT não configurada. Use MQTT_PASS=..., --mqtt-pass=... ou rode ./sensorclima.sh dev (user secrets).");
        int GetInt(string key, int fallback) => int.TryParse(Get(key, ""), out var v) ? v : fallback;

        return new Settings(
            Get("MQTT_HOST", "localhost"), GetInt("MQTT_PORT", 1883),
            Get("MQTT_USER", "admin"), password,
            Get("BASE_TOPIC", "sensors/readings").TrimEnd('/'), GetInt("INTERVAL_MS", 2000),
            Get("LOCATION", "ESCRITORIO"), GetInt("INVALID_EVERY", 0), GetInt("CYCLES", 0),
            !string.Equals(Get("RAIN", "true"), "false", StringComparison.OrdinalIgnoreCase),
            double.TryParse(Get("RAIN_START_CHANCE", ""), CultureInfo.InvariantCulture, out var chance) ? chance : 0.004,
            Math.Max(1, GetInt("RAIN_HEARTBEAT_CYCLES", 30)),
            double.TryParse(Get("ELEVATION_M", ""), CultureInfo.InvariantCulture, out var elevation) ? elevation : 0);
    }
}

/// <summary>Clima de escritório plausível: variação diária lenta + ruído + random walk do ar interno.</summary>
internal sealed class WeatherModel(double elevationMeters = 0)
{
    private double _eco2 = 520, _etvoc = 40, _pressureHpa = 1013.2;

    public (double Temperature, double Humidity, double PressurePa, double Altitude, double ECO2, double ETVOC) Next()
    {
        var hour = DateTime.Now.TimeOfDay.TotalHours;
        var daily = Math.Sin((hour - 9) / 24 * 2 * Math.PI);
        var temperature = 24 + 2.5 * daily + Noise(0.08);
        var humidity = Math.Clamp(58 - 6 * daily + Noise(0.4), 20, 95);
        _pressureHpa = Math.Clamp(_pressureHpa + Noise(0.05), 995, 1030);
        // _pressureHpa é a pressão ao nível do mar; o sensor mede a da estação (fórmula hipsométrica, inversa da usada na central)
        var h = elevationMeters;
        var station = _pressureHpa * Math.Pow(1 - 0.0065 * h / (temperature + 0.0065 * h + 273.15), 5.257);
        var altitude = 44330 * (1 - Math.Pow(station / 1013.25, 1 / 5.255));
        _eco2 = Math.Clamp(_eco2 + Noise(12) + (_eco2 < 900 ? 1.5 : -3), 400, 2400);
        _etvoc = Math.Clamp((_eco2 - 400) * 0.15 + Noise(4), 0, 1100);
        return (temperature, humidity, station * 100, altitude, _eco2, _etvoc);
    }

    private static double Noise(double amplitude) => (Random.Shared.NextDouble() * 2 - 1) * amplitude;
}

/// <summary>
/// Pluviômetro de báscula: pancadas de chuva aleatórias (intensidade em random walk) convertidas em basculadas de
/// 0,25 mm. Começa num total "antigo" como o contador persistido em NVS do ESP32.
/// </summary>
internal sealed class RainGaugeModel(double startChance)
{
    private const double MmPerTip = 0.25;
    private double _pending;
    private TimeSpan _remaining;

    public long TotalTips { get; private set; } = Random.Shared.Next(500, 5000);
    public double IntensityMmPerHour { get; private set; }

    public long Next(TimeSpan elapsed)
    {
        if (_remaining <= TimeSpan.Zero)
        {
            IntensityMmPerHour = 0;
            if (Random.Shared.NextDouble() < startChance)
            {
                _remaining = TimeSpan.FromMinutes(Random.Shared.Next(4, 25));
                IntensityMmPerHour = 2 + Random.Shared.NextDouble() * 20;
            }
        }
        else
        {
            _remaining -= elapsed;
            IntensityMmPerHour = Math.Clamp(IntensityMmPerHour + (Random.Shared.NextDouble() * 2 - 1) * 3, 0.5, 80);
            _pending += IntensityMmPerHour * elapsed.TotalHours / MmPerTip;
            var tips = (long)_pending;
            _pending -= tips;
            TotalTips += tips;
        }
        return TotalTips;
    }
}
