using FluentValidation;
using SensorClimaCMC.Application.Abstractions.Messaging.Cqrs;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Mappings;
using SensorClimaCMC.Contracts.Common;
using SensorClimaCMC.Contracts.Readings;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Application.Features.Readings;

// ---------- GetReadings (histórico paginado) ----------
public sealed record GetReadingsQuery(Guid? SensorId, int? Type, DateTime? From, DateTime? To, int Page = 1, int PageSize = 50)
    : IQuery<PagedResult<ReadingDto>>;

internal sealed class GetReadingsQueryValidator : AbstractValidator<GetReadingsQuery>
{
    public GetReadingsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 500);
        RuleFor(x => x.Type).Must(t => t is null || SensorReadingTypeExtensions.IsDefinedType(t.Value)).WithMessage("Tipo de leitura inválido.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From <= x.To).WithMessage("'From' deve ser anterior a 'To'.");
    }
}

internal sealed class GetReadingsQueryHandler(IReadingRepository readings) : IQueryHandler<GetReadingsQuery, PagedResult<ReadingDto>>
{
    public async Task<Result<PagedResult<ReadingDto>>> Handle(GetReadingsQuery q, CancellationToken ct)
    {
        var (items, total) = await readings.GetPagedAsync(
            new ReadingFilter(q.SensorId, q.Type, q.From?.ToUniversalTime(), q.To?.ToUniversalTime(), q.Page, q.PageSize), ct);
        return new PagedResult<ReadingDto>(items.Select(r => r.ToDto()).ToList(), q.Page, q.PageSize, total);
    }
}

// ---------- GetLatestReadings ----------
public sealed record GetLatestReadingsQuery(Guid? SensorId = null) : IQuery<IReadOnlyList<LatestReadingDto>>;

internal sealed class GetLatestReadingsQueryHandler(IReadingRepository readings)
    : IQueryHandler<GetLatestReadingsQuery, IReadOnlyList<LatestReadingDto>>
{
    public async Task<Result<IReadOnlyList<LatestReadingDto>>> Handle(GetLatestReadingsQuery q, CancellationToken ct)
    {
        var rows = await readings.GetLatestAsync(q.SensorId, activeOnly: false, ct);
        return rows.Select(r => r.ToDto()).ToList();
    }
}

// ---------- GetReadingSeries (agregação por bucket de tempo) ----------
public sealed record GetReadingSeriesQuery(Guid SensorId, int Type, DateTime? From, DateTime? To, int? BucketSeconds)
    : IQuery<ReadingSeriesDto>;

internal sealed class GetReadingSeriesQueryValidator : AbstractValidator<GetReadingSeriesQuery>
{
    public GetReadingSeriesQueryValidator()
    {
        RuleFor(x => x.SensorId).NotEmpty();
        RuleFor(x => x.Type).Must(SensorReadingTypeExtensions.IsDefinedType).WithMessage("Tipo de leitura inválido.");
        RuleFor(x => x.BucketSeconds).InclusiveBetween(1, 86_400).When(x => x.BucketSeconds.HasValue);
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From < x.To).WithMessage("'From' deve ser anterior a 'To'.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || (x.To.Value - x.From.Value).TotalDays <= 366)
            .WithMessage("O intervalo máximo é de 366 dias.");
    }
}

internal sealed class GetReadingSeriesQueryHandler(IReadingRepository readings, TimeProvider clock)
    : IQueryHandler<GetReadingSeriesQuery, ReadingSeriesDto>
{
    /// <summary>Quantidade alvo de pontos quando o bucket não é informado.</summary>
    internal const int TargetPoints = 240;

    public async Task<Result<ReadingSeriesDto>> Handle(GetReadingSeriesQuery q, CancellationToken ct)
    {
        var to = q.To?.ToUniversalTime() ?? clock.GetUtcNow().UtcDateTime;
        var from = q.From?.ToUniversalTime() ?? to.AddHours(-1);
        var bucket = q.BucketSeconds ?? AutoBucket(from, to);
        var type = (SensorReadingType)q.Type;

        var points = await readings.GetSeriesAsync(q.SensorId, type, from, to, bucket, ct);
        return new ReadingSeriesDto(q.SensorId, q.Type, type.Unit(), from, to, bucket, points.Select(p => p.ToDto()).ToList());
    }

    internal static int AutoBucket(DateTime from, DateTime to) =>
        Math.Max(2, (int)Math.Ceiling((to - from).TotalSeconds / TargetPoints));
}

// ---------- GetReadingStats ----------
public sealed record GetReadingStatsQuery(Guid SensorId, int Type, DateTime? From, DateTime? To) : IQuery<ReadingStatsDto>;

internal sealed class GetReadingStatsQueryValidator : AbstractValidator<GetReadingStatsQuery>
{
    public GetReadingStatsQueryValidator()
    {
        RuleFor(x => x.SensorId).NotEmpty();
        RuleFor(x => x.Type).Must(SensorReadingTypeExtensions.IsDefinedType).WithMessage("Tipo de leitura inválido.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From < x.To).WithMessage("'From' deve ser anterior a 'To'.");
    }
}

internal sealed class GetReadingStatsQueryHandler(IReadingRepository readings, TimeProvider clock)
    : IQueryHandler<GetReadingStatsQuery, ReadingStatsDto>
{
    public async Task<Result<ReadingStatsDto>> Handle(GetReadingStatsQuery q, CancellationToken ct)
    {
        var to = q.To?.ToUniversalTime() ?? clock.GetUtcNow().UtcDateTime;
        var from = q.From?.ToUniversalTime() ?? to.AddHours(-24);
        var type = (SensorReadingType)q.Type;
        var s = await readings.GetStatsAsync(q.SensorId, type, from, to, ct);
        return new ReadingStatsDto(q.SensorId, q.Type, type.Unit(), from, to, s.Count, s.Min, s.Max, s.Avg, s.Last, s.LastAt);
    }
}

// ---------- GetReadingTypes ----------
public sealed record GetReadingTypesQuery : IQuery<IReadOnlyList<ReadingTypeDto>>;

internal sealed class GetReadingTypesQueryHandler(IReadingTypeRepository types) : IQueryHandler<GetReadingTypesQuery, IReadOnlyList<ReadingTypeDto>>
{
    public async Task<Result<IReadOnlyList<ReadingTypeDto>>> Handle(GetReadingTypesQuery request, CancellationToken ct)
    {
        var all = await types.GetAllAsync(ct);
        return all.Select(t => t.ToDto()).ToList();
    }
}
