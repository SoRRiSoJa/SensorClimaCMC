using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SensorClimaCMC.Application;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Features.Readings;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Tests.Application;

public class ValidationBehaviorTests
{
    private static IServiceProvider Provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddScoped(_ => Substitute.For<IUnitOfWork>());
        services.AddScoped(_ => Substitute.For<IReadingRepository>());
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Consulta_invalida_retorna_Result_de_validacao_sem_chamar_o_handler()
    {
        using var scope = Provider().CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var result = await sender.Send(new GetReadingsQuery(null, Type: 5, null, null, Page: 0, PageSize: 10_000), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Validation);
        result.Error.Details!.Keys.ShouldBe(["Page", "PageSize", "Type"], ignoreOrder: true);
        await scope.ServiceProvider.GetRequiredService<IReadingRepository>()
            .DidNotReceive().GetPagedAsync(Arg.Any<ReadingFilter>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Validators_sao_registrados_como_Transient()
    {
        var services = new ServiceCollection();
        services.AddApplication();
        services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(IValidator<>))
            .ShouldAllBe(d => d.Lifetime == ServiceLifetime.Transient);
    }

    [Theory]
    [InlineData(3600, 15)]
    [InlineData(86_400, 360)]
    [InlineData(60, 2)]
    public void Bucket_automatico_mira_240_pontos(int rangeSeconds, int expected) =>
        GetReadingSeriesQueryHandler.AutoBucket(DateTime.UnixEpoch, DateTime.UnixEpoch.AddSeconds(rangeSeconds)).ShouldBe(expected);
}
