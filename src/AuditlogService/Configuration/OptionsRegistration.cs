namespace Pitstop.AuditlogService.Configuration;

public static class OptionsRegistration
{
    /// <summary>
    /// Bind the <see cref="AuditlogOptions"/> to the <c>Auditlog</c> config-section and register the
    /// <see cref="AuditlogWorkerConfig"/> with the resolved log path. ValidateOnStart makes a missing setting stop
    /// the service at startup, with the name of the setting in the error.
    /// </summary>
    public static IServiceCollection AddAuditlogOptions(this IServiceCollection services)
    {
        services.AddOptions<AuditlogOptions>()
            .BindConfiguration(AuditlogOptions.SECTION_NAME)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(serviceProvider =>
            AuditlogWorkerConfig.CreateFrom(serviceProvider.GetRequiredService<IOptions<AuditlogOptions>>().Value.Path));
        return services;
    }
}
