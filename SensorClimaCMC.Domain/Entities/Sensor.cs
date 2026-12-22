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

    /// <summary>Calibração padrão do pluviômetro de báscula (mm de chuva por basculada) até o usuário calibrar.</summary>
    public const decimal DefaultRainMmPerTip = 0.25m;
    public const decimal MinRainMmPerTip = 0.01m;
    public const decimal MaxRainMmPerTip = 10m;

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
    /// <summary>Calibração do pluviômetro (mm por basculada); nulo = <see cref="DefaultRainMmPerTip"/>. Só vale para <see cref="SensorModel.RainGauge"/>.</summary>
    public decimal? RainMmPerTip { get; private set; }

    /// <summary>Fator efetivo mm/basculada (nulo para sensores que não são pluviômetro).</summary>
    public decimal? EffectiveRainMmPerTip => Model == SensorModel.RainGauge ? RainMmPerTip ?? DefaultRainMmPerTip : null;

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
        bool isActive, DateTime createdAt, DateTime? updatedAt, DateTime? lastReadingAt, decimal? rainMmPerTip = null) => new()
    {
        Id = id, Name = name, Model = model, Location = location, DeviceId = deviceId, IsActive = isActive,
        CreatedAt = createdAt, UpdatedAt = updatedAt, LastReadingAt = lastReadingAt, RainMmPerTip = rainMmPerTip
    };

    /// <param name="rainMmPerTip">Nova calibração do pluviômetro; nulo mantém a atual (ignorado em outros modelos).</param>
    public Result Update(string name, string? location, bool isActive, DateTime now, decimal? rainMmPerTip = null)
    {
        var nameCheck = ValidateName(name);
        if (nameCheck.IsFailure) return nameCheck;
        if (rainMmPerTip is { } mm && (mm < MinRainMmPerTip || mm > MaxRainMmPerTip))
            return DomainErrors.Sensor.InvalidRainMmPerTip(MinRainMmPerTip, MaxRainMmPerTip);

        Name = name.Trim();
        Location = Truncate(location?.Trim(), LocationMaxLength);
        IsActive = isActive;
        if (Model == SensorModel.Unknown) Model = ParseDescription(Name).Model;
        if (rainMmPerTip is { } factor && Model == SensorModel.RainGauge) RainMmPerTip = Math.Round(factor, 4);
        UpdatedAt = now;
        return Result.Success();
    }

    public void RegisterReading(DateTime at)
    {
        if (LastReadingAt is null || at > LastReadingAt) LastReadingAt = at;
    }

    /// <summary>Nomes do modelo aceitos na descrição além do nome do enum (firmware em português).</summary>
    private static readonly Dictionary<string, SensorModel> ModelAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PLUVIOMETRO"] = SensorModel.RainGauge,
        ["PLUVIÔMETRO"] = SensorModel.RainGauge,
        ["RAIN"] = SensorModel.RainGauge
    };

    /// <summary>"BME280 - ESCRITORIO" → (BME280, "ESCRITORIO"); "PLUVIOMETRO - QUINTAL" → (RainGauge, "QUINTAL").</summary>
    public static (SensorModel Model, string? Location) ParseDescription(string description)
    {
        if (string.IsNullOrWhiteSpace(description)) return (SensorModel.Unknown, null);

        var parts = description.Split('-', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var model = ModelAliases.TryGetValue(parts[0], out var alias) ? alias
            : Enum.TryParse<SensorModel>(parts[0], ignoreCase: true, out var m) && Enum.IsDefined(m) ? m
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
