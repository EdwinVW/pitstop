namespace Pitstop.Infrastructure.Messaging.Configuration;

public static class Configuration
{
    public const string HANDLER_SECTION_NAME = "RabbitMQHandler";
    public const string PUBLISHER_SECTION_NAME = "RabbitMQPublisher";

    private const int DEFAULT_PORT = 5672;
    private const string DEFAULT_VIRTUAL_HOST = "/";

    /// <summary>
    /// Register a RabbitMQ message-handler (singleton) using the settings in the 'RabbitMQHandler' config-section.
    /// </summary>
    public static void UseRabbitMQMessageHandler(this IServiceCollection services, IConfiguration config)
    {
        // The settings are read once into a local that the factory captures, so every registration
        // keeps its own settings (also when a service registers both a handler and a publisher).
        RabbitMQSettings settings = ReadSettings(config, HANDLER_SECTION_NAME);
        services.AddSingleton<IMessageHandler>(_ => new RabbitMQMessageHandler(
            [settings.Host], settings.VirtualHost, settings.UserName, settings.Password,
            settings.Exchange, settings.Queue, settings.RoutingKey, settings.Port, settings.PrefetchCount));
    }

    /// <summary>
    /// Register a RabbitMQ message-publisher (singleton) using the settings in the 'RabbitMQPublisher' config-section.
    /// </summary>
    /// <remarks>
    /// The publisher is a singleton because it holds one long-lived connection to the broker.
    /// </remarks>
    public static void UseRabbitMQMessagePublisher(this IServiceCollection services, IConfiguration config)
    {
        RabbitMQSettings settings = ReadSettings(config, PUBLISHER_SECTION_NAME);
        services.AddSingleton<IMessagePublisher>(_ => new RabbitMQMessagePublisher(
            [settings.Host], settings.VirtualHost, settings.UserName, settings.Password,
            settings.Exchange, settings.Port));
    }

    /// <summary>
    /// Read and validate the RabbitMQ settings from the specified config-section.
    /// </summary>
    /// <exception cref="InvalidConfigurationException">The section is missing or contains invalid settings.</exception>
    public static RabbitMQSettings ReadSettings(IConfiguration config, string sectionName)
    {
        var configSection = config.GetSection(sectionName);
        if (!configSection.Exists())
        {
            throw new InvalidConfigurationException($"Required config-section '{sectionName}' not found.");
        }

        var errors = new List<string>();
        bool isHandler = sectionName == HANDLER_SECTION_NAME;

        string host = ReadRequired(configSection, "Host", errors);
        string virtualHost = ReadOptional(configSection, "VirtualHost") ?? DEFAULT_VIRTUAL_HOST;
        int port = ReadPort(configSection, errors);
        string userName = ReadRequired(configSection, "UserName", errors);
        string password = ReadRequired(configSection, "Password", errors);
        string exchange = ReadRequired(configSection, "Exchange", errors);
        string queue = isHandler ? ReadRequired(configSection, "Queue", errors) : null;
        string routingKey = isHandler ? ReadOptional(configSection, "RoutingKey") ?? "" : null;
        ushort prefetchCount = isHandler ? ReadPrefetchCount(configSection, errors) : RabbitMQMessageHandler.DEFAULT_PREFETCH_COUNT;

        if (errors.Count > 0)
        {
            var errorMessage = new StringBuilder("Invalid RabbitMQ configuration:");
            errors.ForEach(e => errorMessage.AppendLine().Append(e));
            throw new InvalidConfigurationException(errorMessage.ToString());
        }

        return new RabbitMQSettings(host, virtualHost, port, userName, password, exchange, queue, routingKey,
            prefetchCount);
    }

    private static string ReadRequired(IConfigurationSection configSection, string key, List<string> errors)
    {
        string value = configSection[key];
        if (string.IsNullOrEmpty(value))
        {
            errors.Add($"Required config-setting '{key}' not found.");
        }
        return value;
    }

    private static string ReadOptional(IConfigurationSection configSection, string key)
    {
        string value = configSection[key];
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static int ReadPort(IConfigurationSection configSection, List<string> errors)
    {
        string portSetting = ReadOptional(configSection, "Port");
        if (portSetting == null)
        {
            return DEFAULT_PORT;
        }

        if (!int.TryParse(portSetting, out int port))
        {
            errors.Add("Unable to parse config-setting 'Port' into an integer.");
        }
        return port;
    }

    private static ushort ReadPrefetchCount(IConfigurationSection configSection, List<string> errors)
    {
        string prefetchSetting = ReadOptional(configSection, "PrefetchCount");
        if (prefetchSetting == null)
        {
            return RabbitMQMessageHandler.DEFAULT_PREFETCH_COUNT;
        }

        // 0 means "unlimited" in RabbitMQ, which is exactly what this setting is meant to prevent.
        if (!ushort.TryParse(prefetchSetting, out ushort prefetchCount) || prefetchCount == 0)
        {
            errors.Add("Config-setting 'PrefetchCount' must be an integer between 1 and 65535.");
        }
        return prefetchCount;
    }
}
