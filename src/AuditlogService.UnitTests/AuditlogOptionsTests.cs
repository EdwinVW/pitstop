using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pitstop.AuditlogService.Configuration;

namespace Pitstop.AuditlogService.UnitTests;

[TestClass]
public class AuditlogOptionsTests
{
    [TestMethod]
    public async Task Configured_Path_Should_Be_Resolved_Into_The_Worker_Config()
    {
        // arrange: the same lowercase key as in the appsettings files.
        string absolutePath = Path.Combine(Path.GetTempPath(), "some", "auditlog");
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>
        {
            ["Auditlog:path"] = absolutePath
        });

        // act
        await ValidateOnStartAsync(serviceProvider);
        var config = serviceProvider.GetRequiredService<AuditlogWorkerConfig>();

        // assert
        Assert.AreEqual(Path.GetFullPath(absolutePath), config.LogPath);
    }

    [TestMethod]
    public async Task Missing_Path_Should_Fail_At_Startup_With_The_Name_Of_The_Setting()
    {
        // arrange
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>());

        // act
        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => ValidateOnStartAsync(serviceProvider));

        // assert
        StringAssert.Contains(exception.Message, "The Path field is required.");
    }

    [TestMethod]
    [DataRow("appsettings.Development.json")]
    [DataRow("appsettings.Production.json")]
    public async Task Shipped_Settings_Should_Be_Valid(string settingsFile)
    {
        // arrange: the settings files of the service are copied to the test output folder.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, settingsFile))
            .Build();
        using var serviceProvider = CreateServiceProvider(configuration);

        // act & assert: doesn't throw.
        await ValidateOnStartAsync(serviceProvider);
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

    private static ServiceProvider CreateServiceProvider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddAuditlogOptions();
        return services.BuildServiceProvider();
    }
}
