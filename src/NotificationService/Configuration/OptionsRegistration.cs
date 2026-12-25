namespace Pitstop.NotificationService.Configuration;

public static class OptionsRegistration
{
    /// <summary>
    /// Bind the <see cref="EmailOptions"/> to the <c>Email</c> config-section. ValidateOnStart makes a missing or
    /// invalid setting stop the service at startup, with the name of the setting in the error.
    /// </summary>
    public static IServiceCollection AddEmailOptions(this IServiceCollection services)
    {
        services.AddOptions<EmailOptions>()
            .BindConfiguration(EmailOptions.SECTION_NAME)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        return services;
    }
}
