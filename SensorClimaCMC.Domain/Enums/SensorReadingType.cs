namespace SensorClimaCMC.Domain.Enums;

/// <summary>
/// Campo <c>type</c> da struct <c>SensorReading</c> do firmware RemoteSensor
/// (também é o último nível do tópico MQTT: <c>sensors/readings/{type}</c>).
/// O valor 5 não é utilizado pelo firmware atual.
/// <see cref="RainTips"/> é um contador acumulado (não uma grandeza instantânea): a chuva em mm é a diferença
/// entre leituras × <c>Sensor.RainMmPerTip</c>.
/// </summary>
public enum SensorReadingType
{
    Temperature = 1,
    Humidity = 2,
    Pressure = 3,
    Altitude = 4,
    ECO2 = 6,
    ETVOC = 7,
    /// <summary>Total de basculadas do pluviômetro desde a instalação (persistido em NVS no ESP32).</summary>
    RainTips = 8
}
