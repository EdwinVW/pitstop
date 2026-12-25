using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pitstop.NotificationService.Configuration;

namespace Pitstop.NotificationService.UnitTests.ConfigurationTests;

[TestClass]
public class EmailOptionsTests
{
    [TestMethod]
    public async Task Valid_Settings_Should_Be_Bound()
    {
        // arrange
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>
        {
            ["Email:Host"] = "mailserver",
            ["Email:Port"] = "1025",
            ["Email:User"] = "mailuser",
            ["Email:Pwd"] = "secret"
        });

        // act
        await ValidateOnStartAsync(serviceProvider);
        EmailOptions options = serviceProvider.GetRequiredService<IOptions<EmailOptions>>().Value;

        // assert
        Assert.AreEqual("mailserver", options.Host);
        Assert.AreEqual(1025, options.Port);
        Assert.AreEqual("mailuser", options.User);
        Assert.AreEqual("secret", options.Pwd);
    }

    [TestMethod]
    public async Task Missing_Settings_Should_Fail_At_Startup_With_The_Names_Of_The_Settings()
    {
        // arrange
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>());

        // act
        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => ValidateOnStartAsync(serviceProvider));

        // assert
        StringAssert.Contains(exception.Message, "The Host field is required.");
        StringAssert.Contains(exception.Message, "The field Port must be between 1 and 65535.");
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("65536")]
    public async Task Port_Out_Of_Range_Should_Fail_At_Startup(string port)
    {
        // arrange
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>
        {
            ["Email:Host"] = "mailserver",
            ["Email:Port"] = port
        });

        // act & assert
        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => ValidateOnStartAsync(serviceProvider));
        StringAssert.Contains(exception.Message, "Port");
    }

    [TestMethod]
    public async Task Without_User_And_Password_Should_Be_Valid()
    {
        // arrange: an SMTP server without authentication.
        using var serviceProvider = CreateServiceProvider(new Dictionary<string, string>
        {
            ["Email:Host"] = "mailserver",
            ["Email:Port"] = "25"
        });

        // act & assert: doesn't throw.
        await ValidateOnStartAsync(serviceProvider);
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
        services.AddEmailOptions();
        return services.BuildServiceProvider();
    }
}
