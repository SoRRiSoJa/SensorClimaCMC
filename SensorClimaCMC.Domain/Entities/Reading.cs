using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Services;

namespace SensorClimaCMC.Domain.Entities;

/// <summary>Leitura persistida de uma grandeza de um sensor.</summary>
public sealed class Reading
{
    public const int DescriptionMaxLength = 500;

    private Reading() { } // Dapper

    public Guid Id { get; private set; }
    public Guid SensorId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public SensorReadingType Type { get; private set; }
    /// <summary>Valor normalizado na unidade do catálogo (ex.: pressão em hPa).</summary>
    public decimal Value { get; private set; }
    /// <summary>Valor como recebido do firmware, quando difere do normalizado.</summary>
    public decimal? RawValue { get; private set; }
    public DateTime RegisterDate { get; private set; }
    public Guid? InboxMessageId { get; private set; }

    public static Result<Reading> Create(Sensor sensor, SensorReadingType type, decimal rawValue, DateTime registerDate, Guid? inboxMessageId = null)
    {
        ArgumentNullException.ThrowIfNull(sensor);

        if (!Enum.IsDefined(type)) return DomainErrors.Reading.UnknownType((int)type);
        if (!type.IsSupportedBy(sensor.Model))
            return DomainErrors.Reading.TypeNotSupported(type.ToString(), sensor.Model.ToString());

        if (ReadingValueNormalizer.IsCounter(type) && rawValue != decimal.Truncate(rawValue))
            return DomainErrors.Reading.NotACounter(type.ToString(), rawValue);

        var value = ReadingValueNormalizer.Normalize(type, rawValue);
        var (min, max) = ReadingValueNormalizer.PhysicalRange(type);
        if (value < min || value > max)
            return DomainErrors.Reading.OutOfRange(type.ToString(), value, min, max);

        var description = sensor.Name.Length <= DescriptionMaxLength ? sensor.Name : sensor.Name[..DescriptionMaxLength];

        return new Reading
        {
            Id = Guid.CreateVersion7(registerDate),
            SensorId = sensor.Id,
            Description = description,
            Type = type,
            Value = value,
            RawValue = value == Math.Round(rawValue, 4) ? null : Math.Round(rawValue, 4),
            RegisterDate = registerDate,
            InboxMessageId = inboxMessageId
        };
    }

    public static Reading Restore(Guid id, Guid sensorId, string description, SensorReadingType type, decimal value,
        decimal? rawValue, DateTime registerDate, Guid? inboxMessageId) => new()
    {
        Id = id, SensorId = sensorId, Description = description, Type = type, Value = value,
        RawValue = rawValue, RegisterDate = registerDate, InboxMessageId = inboxMessageId
    };
}
