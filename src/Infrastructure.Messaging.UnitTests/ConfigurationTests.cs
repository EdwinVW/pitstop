namespace Pitstop.Infrastructure.Messaging.UnitTests;

[TestClass]
public class ConfigurationTests
{
    [TestMethod]
    public void ReadSettings_With_Minimal_Handler_Section_Should_Apply_Defaults()
    {
        // arrange
        IConfiguration config = CreateConfig(new()
        {
            ["RabbitMQHandler:Host"] = "rabbitmq",
            ["RabbitMQHandler:UserName"] = "user",
            ["RabbitMQHandler:Password"] = "secret",
            ["RabbitMQHandler:Exchange"] = "Pitstop",
            ["RabbitMQHandler:Queue"] = "Invoicing"
        });

        // act
        RabbitMQSettings settings = Configuration.Configuration.ReadSettings(config, "RabbitMQHandler");

        // assert
        Assert.AreEqual(new RabbitMQSettings("rabbitmq", "/", 5672, "user", "secret", "Pitstop", "Invoicing", "", 10),
            settings);
    }

    [TestMethod]
    public void ReadSettings_With_Optional_Handler_Settings_Should_Use_Them()
    {
        // arrange
        IConfiguration config = CreateConfig(new()
        {
            ["RabbitMQHandler:Host"] = "rabbitmq",
            ["RabbitMQHandler:VirtualHost"] = "pitstop",
            ["RabbitMQHandler:Port"] = "5673",
            ["RabbitMQHandler:UserName"] = "user",
            ["RabbitMQHandler:Password"] = "secret",
            ["RabbitMQHandler:Exchange"] = "Pitstop",
            ["RabbitMQHandler:Queue"] = "Invoicing",
            ["RabbitMQHandler:RoutingKey"] = "invoices",
            ["RabbitMQHandler:PrefetchCount"] = "25"
        });

        // act
        RabbitMQSettings settings = Configuration.Configuration.ReadSettings(config, "RabbitMQHandler");

        // assert
        Assert.AreEqual(
            new RabbitMQSettings("rabbitmq", "pitstop", 5673, "user", "secret", "Pitstop", "Invoicing", "invoices", 25),
            settings);
    }

    [TestMethod]
    public void ReadSettings_For_Publisher_Should_Not_Require_Queue()
    {
        // arrange
        IConfiguration config = CreateConfig(new()
        {
            ["RabbitMQPublisher:Host"] = "rabbitmq",
            ["RabbitMQPublisher:UserName"] = "user",
            ["RabbitMQPublisher:Password"] = "secret",
            ["RabbitMQPublisher:Exchange"] = "Pitstop"
        });

        // act
        RabbitMQSettings settings = Configuration.Configuration.ReadSettings(config, "RabbitMQPublisher");

        // assert
        Assert.AreEqual("Pitstop", settings.Exchange);
        Assert.IsNull(settings.Queue);
    }

    [TestMethod]
    public void ReadSettings_With_Missing_Section_Should_Throw()
    {
        // arrange
        IConfiguration config = CreateConfig(new());

        // act
        var exception = Assert.Throws<InvalidConfigurationException>(() =>
            Configuration.Configuration.ReadSettings(config, "RabbitMQHandler"));

        // assert
        Assert.AreEqual("Required config-section 'RabbitMQHandler' not found.", exception.Message);
    }

    [TestMethod]
    public void ReadSettings_With_Missing_And_Invalid_Settings_Should_Report_All_Errors()
    {
        // arrange
        IConfiguration config = CreateConfig(new()
        {
            ["RabbitMQHandler:Port"] = "not-a-number",
            ["RabbitMQHandler:PrefetchCount"] = "0"
        });

        // act
        var exception = Assert.Throws<InvalidConfigurationException>(() =>
            Configuration.Configuration.ReadSettings(config, "RabbitMQHandler"));

        // assert
        StringAssert.Contains(exception.Message, "'Host' not found");
        StringAssert.Contains(exception.Message, "'UserName' not found");
        StringAssert.Contains(exception.Message, "'Password' not found");
        StringAssert.Contains(exception.Message, "'Exchange' not found");
        StringAssert.Contains(exception.Message, "'Queue' not found");
        StringAssert.Contains(exception.Message, "'Port' into an integer");
        StringAssert.Contains(exception.Message, "'PrefetchCount' must be an integer between 1 and 65535");
    }

    [TestMethod]
    public void UseRabbitMQ_Should_Register_Handler_And_Publisher_As_Singletons()
    {
        // arrange
        IConfiguration config = CreateConfig(new()
        {
            ["RabbitMQHandler:Host"] = "rabbitmq",
            ["RabbitMQHandler:UserName"] = "user",
            ["RabbitMQHandler:Password"] = "secret",
            ["RabbitMQHandler:Exchange"] = "Pitstop",
            ["RabbitMQHandler:Queue"] = "Invoicing",
            ["RabbitMQPublisher:Host"] = "rabbitmq",
            ["RabbitMQPublisher:UserName"] = "user",
            ["RabbitMQPublisher:Password"] = "secret",
            ["RabbitMQPublisher:Exchange"] = "Pitstop"
        });
        var services = new ServiceCollection();

        // act
        services.UseRabbitMQMessageHandler(config);
        services.UseRabbitMQMessagePublisher(config);

        // assert
        Assert.AreEqual(ServiceLifetime.Singleton,
            services.Single(s => s.ServiceType == typeof(IMessageHandler)).Lifetime);
        Assert.AreEqual(ServiceLifetime.Singleton,
            services.Single(s => s.ServiceType == typeof(IMessagePublisher)).Lifetime);

        // Creating the instances doesn't connect to RabbitMQ, so they can be resolved here.
        using ServiceProvider provider = services.BuildServiceProvider();
        Assert.AreSame(provider.GetRequiredService<IMessagePublisher>(),
            provider.GetRequiredService<IMessagePublisher>());
        Assert.IsInstanceOfType<RabbitMQMessageHandler>(provider.GetRequiredService<IMessageHandler>());
    }

    private static IConfiguration CreateConfig(Dictionary<string, string> settings)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }
}
