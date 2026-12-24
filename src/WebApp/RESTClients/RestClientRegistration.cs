namespace Pitstop.WebApp.RESTClients;

public static class RestClientRegistration
{
    // Covers all attempts of one call (including retries); each attempt has its own, shorter timeout.
    private static readonly TimeSpan HTTP_CLIENT_TIMEOUT = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Register the Refit clients for the three APIs. The API locations come from the 'APIServiceLocations'
    /// config-section (host:port).
    /// </summary>
    public static IServiceCollection AddRestClients(this IServiceCollection services)
    {
        RefitSettings settings = CreateRefitSettings();

        AddRestClient<ICustomerManagementAPI>(services, settings, "CustomerManagementAPI");
        AddRestClient<IVehicleManagementAPI>(services, settings, "VehicleManagementAPI");
        AddRestClient<IWorkshopManagementAPI>(services, settings, "WorkshopManagementAPI");
        return services;
    }

    /// <summary>
    /// The Refit settings of the API clients: System.Text.Json with the same conventions as the APIs
    /// (ASP.NET Core web defaults: camelCase, read case-insensitively).
    /// </summary>
    internal static RefitSettings CreateRefitSettings()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            // The commands are classes with public readonly fields; without this they would be sent as {}.
            IncludeFields = true,
            // Refit doesn't build type metadata by reflection itself (it is trim/AOT-first). The WebApp isn't
            // trimmed, so the reflection-based resolver of System.Text.Json is used, like in the APIs.
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
        };
        // The APIs send some enums as text (e.g. the MaintenanceJob status); numeric values are read too.
        options.Converters.Add(new JsonStringEnumConverter());
        return new RefitSettings { ContentSerializer = new SystemTextJsonContentSerializer(options) };
    }

    private static void AddRestClient<TClient>(IServiceCollection services, RefitSettings settings, string apiName)
        where TClient : class
    {
        services
            .AddRefitGeneratedClient<TClient>(settings)
            .ConfigureHttpClient((serviceProvider, httpClient) =>
            {
                string apiHostAndPort = serviceProvider.GetRequiredService<IConfiguration>()
                    .GetSection("APIServiceLocations").GetValue<string>(apiName);
                httpClient.BaseAddress = new Uri($"http://{apiHostAndPort}/api");
                httpClient.Timeout = HTTP_CLIENT_TIMEOUT;
            })
            .AddHttpMessageHandler(() => new TransientRetryHandler());
    }
}
