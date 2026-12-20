using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Domain.Entities;

/// <summary>
/// Sensor físico identificado pela <c>Description</c> publicada pelo ESP32 (ex.: "BME280 - ESCRITORIO").
/// </summary>
public sealed class Sensor
{
    public const int NameMaxLength = 200;
    public const int LocationMaxLength = 100;

    private Sensor() { } // Dapper

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public SensorModel Model { get; private set; }
    public string? Location { get; private set; }
    public string? DeviceId { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public DateTime? LastReadingAt { get; private set; }

    public static Result<Sensor> Create(string name, DateTime now, string? location = null, SensorModel? model = null, string? deviceId = null)
    {
        var nameCheck = ValidateName(name);
        if (nameCheck.IsFailure) return nameCheck.Error;

        var (parsedModel, parsedLocation) = ParseDescription(name);

        return new Sensor
        {
            Id = Guid.CreateVersion7(now),
            Name = name.Trim(),
            Model = model ?? parsedModel,
            Location = Truncate(string.IsNullOrWhiteSpace(location) ? parsedLocation : location.Trim(), LocationMaxLength),
            DeviceId = deviceId,
            IsActive = true,
            CreatedAt = now
        };
    }

    /// <summary>Reconstitui a entidade a partir do armazenamento.</summary>
    public static Sensor Restore(Guid id, string name, SensorModel model, string? location, string? deviceId,
        bool isActive, DateTime createdAt, DateTime? updatedAt, DateTime? lastReadingAt) => new()
    {
        Id = id, Name = name, Model = model, Location = location, DeviceId = deviceId, IsActive = isActive,
        CreatedAt = createdAt, UpdatedAt = updatedAt, LastReadingAt = lastReadingAt
    };

    public Result Update(string name, string? location, bool isActive, DateTime now)
    {
        var nameCheck = ValidateName(name);
        if (nameCheck.IsFailure) return nameCheck;

        Name = name.Trim();
        Location = Truncate(location?.Trim(), LocationMaxLength);
        IsActive = isActive;
        if (Model == SensorModel.Unknown) Model = ParseDescription(Name).Model;
        UpdatedAt = now;
        return Result.Success();
    }

    public void RegisterReading(DateTime at)
    {
        if (LastReadingAt is null || at > LastReadingAt) LastReadingAt = at;
    }

    /// <summary>"BME280 - ESCRITORIO" → (BME280, "ESCRITORIO").</summary>
    public static (SensorModel Model, string? Location) ParseDescription(string description)
    {
        if (string.IsNullOrWhiteSpace(description)) return (SensorModel.Unknown, null);

        var parts = description.Split('-', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var model = Enum.TryParse<SensorModel>(parts[0], ignoreCase: true, out var m) && Enum.IsDefined(m)
            ? m
            : SensorModel.Unknown;
        var location = parts.Length > 1 ? parts[1] : null;
        return (model, location);
    }

    private static Result ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return DomainErrors.Sensor.NameRequired;
        if (name.Trim().Length > NameMaxLength) return DomainErrors.Sensor.NameTooLong(NameMaxLength);
        return Result.Success();
    }

    private static string? Truncate(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max];
}
