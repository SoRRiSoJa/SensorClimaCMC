using FluentValidation;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Mappings;
using SensorClimaCMC.Contracts.Sensors;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Application.Features.Sensors;

// ---------- CreateSensor ----------
public sealed record CreateSensorCommand(string Name, string? Location, string? Model, string? DeviceId) : ICommand<SensorDto>;

internal sealed class CreateSensorCommandValidator : AbstractValidator<CreateSensorCommand>
{
    public CreateSensorCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("O nome é obrigatório.").MaximumLength(Sensor.NameMaxLength);
        RuleFor(x => x.Location).MaximumLength(Sensor.LocationMaxLength);
        RuleFor(x => x.DeviceId).MaximumLength(100);
        RuleFor(x => x.Model)
            .Must(m => m is null || Enum.TryParse<SensorModel>(m, true, out _))
            .WithMessage($"Modelo inválido. Valores aceitos: {string.Join(", ", Enum.GetNames<SensorModel>())}.");
    }
}

internal sealed class CreateSensorCommandHandler(ISensorRepository sensors, TimeProvider clock)
    : ICommandHandler<CreateSensorCommand, SensorDto>
{
    public async Task<Result<SensorDto>> Handle(CreateSensorCommand request, CancellationToken ct)
    {
        if (await sensors.ExistsByNameAsync(request.Name.Trim(), null, ct))
            return DomainErrors.Sensor.DuplicateName(request.Name.Trim());

        SensorModel? model = request.Model is null ? null : Enum.Parse<SensorModel>(request.Model, true);
        var created = Sensor.Create(request.Name, clock.GetUtcNow().UtcDateTime, request.Location, model, request.DeviceId);
        if (created.IsFailure) return created.Error;

        await sensors.AddAsync(created.Value, ct);
        return created.Value.ToDto();
    }
}

// ---------- UpdateSensor ----------
public sealed record UpdateSensorCommand(Guid Id, string Name, string? Location, bool IsActive, decimal? RainMmPerTip = null)
    : ICommand<SensorDto>;

internal sealed class UpdateSensorCommandValidator : AbstractValidator<UpdateSensorCommand>
{
    public UpdateSensorCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().WithMessage("O nome é obrigatório.").MaximumLength(Sensor.NameMaxLength);
        RuleFor(x => x.Location).MaximumLength(Sensor.LocationMaxLength);
        RuleFor(x => x.RainMmPerTip!.Value)
            .InclusiveBetween(Sensor.MinRainMmPerTip, Sensor.MaxRainMmPerTip)
            .When(x => x.RainMmPerTip.HasValue)
            .OverridePropertyName(nameof(UpdateSensorCommand.RainMmPerTip))
            .WithMessage($"A calibração do pluviômetro deve ficar entre {Sensor.MinRainMmPerTip} e {Sensor.MaxRainMmPerTip} mm por basculada.");
    }
}

internal sealed class UpdateSensorCommandHandler(ISensorRepository sensors, TimeProvider clock)
    : ICommandHandler<UpdateSensorCommand, SensorDto>
{
    public async Task<Result<SensorDto>> Handle(UpdateSensorCommand request, CancellationToken ct)
    {
        var sensor = await sensors.GetByIdAsync(request.Id, ct);
        if (sensor is null) return DomainErrors.Sensor.NotFound(request.Id);

        if (await sensors.ExistsByNameAsync(request.Name.Trim(), request.Id, ct))
            return DomainErrors.Sensor.DuplicateName(request.Name.Trim());

        var updated = sensor.Update(request.Name, request.Location, request.IsActive, clock.GetUtcNow().UtcDateTime, request.RainMmPerTip);
        if (updated.IsFailure) return updated.Error;

        await sensors.UpdateAsync(sensor, ct);
        return sensor.ToDto();
    }
}

// ---------- DeleteSensor ----------
public sealed record DeleteSensorCommand(Guid Id) : ICommand;

internal sealed class DeleteSensorCommandHandler(ISensorRepository sensors) : ICommandHandler<DeleteSensorCommand>
{
    public async Task<Result> Handle(DeleteSensorCommand request, CancellationToken ct) =>
        await sensors.DeleteAsync(request.Id, ct) ? Result.Success() : DomainErrors.Sensor.NotFound(request.Id);
}
