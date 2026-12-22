namespace SensorClimaCMC.Domain.Enums;

/// <summary>Modelos de sensores suportados pelo firmware (I2C + pluviômetro de báscula).</summary>
public enum SensorModel
{
    Unknown = 0,
    BME280 = 1,
    HDC1080 = 2,
    CCS811 = 3,
    /// <summary>Pluviômetro de báscula com reed switch. No firmware: "PLUVIOMETRO - &lt;LOCAL&gt;".</summary>
    RainGauge = 4
}
