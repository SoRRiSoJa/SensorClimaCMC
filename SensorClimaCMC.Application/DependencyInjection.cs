using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using SensorClimaCMC.Application.Behaviors;
using SensorClimaCMC.Application.Ingestion;

namespace SensorClimaCMC.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            // Ordem: logging (externo) → validação → transação (interno)
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
            cfg.AddOpenBehavior(typeof(TransactionBehavior<,>));
        });

        // Validators: stateless → Transient (registro padrão Scoped do FluentValidation trocado)
        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Transient, includeInternalTypes: true);

        // MessagingOptions é vinculado à configuração em Infrastructure (AddInfrastructure)
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IInboxProcessor, InboxProcessor>();
        services.AddScoped<IOutboxDispatcher, OutboxDispatcher>();
        services.AddScoped<IMessagingMaintenance, MessagingMaintenance>();

        return services;
    }
}
