using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Pitstop.Infrastructure.Messaging.Outbox;

public static class OutboxConfiguration
{
    /// <summary>
    /// Register the transactional outbox: the store (scoped), the <see cref="IOutboxSignal"/> (singleton) and the
    /// <see cref="OutboxDispatcher"/> (hosted service). Requires a registered <see cref="IMessagePublisher"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="storeFactory">Creates the store for the application's database. Called once per dispatch cycle.</param>
    /// <param name="pollingInterval">How often the dispatcher checks for messages without a signal.
    /// Default: <see cref="OutboxDispatcher.DEFAULT_POLLING_INTERVAL"/>.</param>
    public static IServiceCollection AddOutbox(this IServiceCollection services,
        Func<IServiceProvider, IOutboxStore> storeFactory, TimeSpan? pollingInterval = null)
    {
        services.AddScoped(storeFactory);
        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<IOutboxSignal>(sp => sp.GetRequiredService<OutboxSignal>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService(sp => new OutboxDispatcher(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IMessagePublisher>(),
            sp.GetRequiredService<OutboxSignal>(),
            pollingInterval ?? OutboxDispatcher.DEFAULT_POLLING_INTERVAL,
            sp.GetRequiredService<TimeProvider>()));
        return services;
    }
}
