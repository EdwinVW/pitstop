using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pitstop.WebApp.Configuration;

namespace Pitstop.WebApp.UnitTests;

[TestClass]
public class ApiServiceLocationsOptionsTests
{
    [TestMethod]
    public async Task Valid_Locations_Should_Be_Bound()
    {
        // arrange
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>
        {
            ["APIServiceLocations:CustomerManagementAPI"] = "customermanagementapi:5100",
            ["APIServiceLocations:VehicleManagementAPI"] = "vehiclemanagementapi:5000",
            ["APIServiceLocations:WorkshopManagementAPI"] = "workshopmanagementapi:5200"
        });

        // act
        await ValidateOnStartAsync(serviceProvider);
        var options = serviceProvider.GetRequiredService<IOptions<ApiServiceLocationsOptions>>().Value;

        // assert
        Assert.AreEqual("customermanagementapi:5100", options.CustomerManagementAPI);
        Assert.AreEqual("vehiclemanagementapi:5000", options.VehicleManagementAPI);
        Assert.AreEqual("workshopmanagementapi:5200", options.WorkshopManagementAPI);
    }

    [TestMethod]
    public async Task Missing_Locations_Should_Fail_At_Startup_With_The_Names_Of_The_Settings()
    {
        // arrange
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>());

        // act
        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => ValidateOnStartAsync(serviceProvider));

        // assert
        StringAssert.Contains(exception.Message, "The CustomerManagementAPI field is required.");
        StringAssert.Contains(exception.Message, "The VehicleManagementAPI field is required.");
        StringAssert.Contains(exception.Message, "The WorkshopManagementAPI field is required.");
    }

    [TestMethod]
    [DataRow("http://customermanagementapi:5100")]
    [DataRow("customermanagementapi")]
    [DataRow("customermanagementapi:5100/api")]
    public async Task Location_Not_In_Host_And_Port_Format_Should_Fail_At_Startup(string location)
    {
        // arrange
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>
        {
            ["APIServiceLocations:CustomerManagementAPI"] = location,
            ["APIServiceLocations:VehicleManagementAPI"] = "vehiclemanagementapi:5000",
            ["APIServiceLocations:WorkshopManagementAPI"] = "workshopmanagementapi:5200"
        });

        // act
        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => ValidateOnStartAsync(serviceProvider));

        // assert
        StringAssert.Contains(exception.Message, "The CustomerManagementAPI setting must have the format host:port.");
    }

    [TestMethod]
    [DataRow("appsettings.Development.json")]
    [DataRow("appsettings.Production.json")]
    public async Task Shipped_Settings_Should_Be_Valid(string settingsFile)
    {
        // arrange: the settings files of the WebApp are copied to the test output folder.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, settingsFile))
            .Build();
        using var serviceProvider = CreateServiceProvider(configuration);

        // act & assert: doesn't throw.
        await ValidateOnStartAsync(serviceProvider);
    }

    [TestMethod]
    public void CreateBaseAddress_Should_Add_Scheme_And_Api_Path()
    {
        // act
        Uri baseAddress = RestClientRegistration.CreateBaseAddress("customermanagementapi:5100");

        // assert
        Assert.AreEqual(new Uri("http://customermanagementapi:5100/api"), baseAddress);
    }

    /// <summary>
    /// Runs the validation that ValidateOnStart registers, like the host does when it starts.
    /// </summary>
    private static Task ValidateOnStartAsync(IServiceProvider serviceProvider)
    {
        return serviceProvider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);
    }

    private static ServiceProvider CreateServiceProvider(Dictionary<string, string> settings)
    {
        return CreateServiceProvider(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }

    /// <summary>
    /// Registers the REST clients the way the WebApp does, so the test covers the options registration in it.
    /// </summary>
    private static ServiceProvider CreateServiceProvider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddRestClients();
        return services.BuildServiceProvider();
    }
}
