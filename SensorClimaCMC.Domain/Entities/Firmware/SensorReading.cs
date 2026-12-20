using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Entities.Firmware;

/// <summary>
/// Espelho da struct C do firmware:
/// <code>
/// typedef struct {
///   String description;  // Ex: "BME280 - ESCRITORIO"
///   uint8_t type;        // 1-7
///   float value;         // Valor da leitura
/// } SensorReading;
/// </code>
/// É exatamente o conteúdo do payload MQTT: <c>{"Description":"...","Type":1,"Value":25.45}</c>.
/// </summary>
public sealed record SensorReading(string Description, SensorReadingType Type, decimal Value);
