namespace SensorClimaCMC.Domain.Enums;

/// <summary>Modelos de sensores I2C suportados pelo firmware.</summary>
public enum SensorModel
{
    Unknown = 0,
    BME280 = 1,
    HDC1080 = 2,
    CCS811 = 3
}
