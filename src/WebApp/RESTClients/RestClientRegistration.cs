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
        // The APIs (de)serialize with Newtonsoft.Json, so the clients do too.
        var settings = new RefitSettings { ContentSerializer = new NewtonsoftJsonContentSerializer() };

        AddRestClient<ICustomerManagementAPI>(services, settings, "CustomerManagementAPI");
        AddRestClient<IVehicleManagementAPI>(services, settings, "VehicleManagementAPI");
        AddRestClient<IWorkshopManagementAPI>(services, settings, "WorkshopManagementAPI");
        return services;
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
