using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Shared.Infrastructure.Idempotency;

/// <summary>Wires the idempotency filter into a service.</summary>
public static class IdempotencyExtensions
{
    /// <summary>
    /// Exposes the service's DbContext as IProcessedMessageDbContext so the shared
    /// filter can use it. Call once, next to AddDbContext.
    /// </summary>
    public static IServiceCollection AddIdempotency<TContext>(this IServiceCollection services)
        where TContext : DbContext, IProcessedMessageDbContext
    {
        services.AddScoped<IProcessedMessageDbContext>(sp => sp.GetRequiredService<TContext>());
        return services;
    }

    /// <summary>
    /// Call this while configuring receive endpoints. Registering the filter as a
    /// *scoped* filter means it shares the consumer's DI scope - and therefore the
    /// same DbContext instance the consumer works with.
    /// </summary>
    public static void UseIdempotency(this IConsumePipeConfigurator configurator,
        IRegistrationContext registrationContext)
    {
        configurator.UseConsumeFilter(typeof(IdempotencyFilter<>), registrationContext);
    }
}
