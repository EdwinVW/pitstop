namespace Pitstop.UITest;

public static class TestConstants
{
    public static Uri PitstopStartUrl => new Uri("http://localhost:7005");

    /// <summary>
    /// Maximum time to wait for the WorkshopManagementEventHandler to process events via RabbitMQ
    /// and add customers and vehicles to its read model. The tests poll until then, instead of waiting a fixed time.
    /// </summary>
    public static readonly TimeSpan EventProcessingTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Time between two checks while polling for the result of event processing.
    /// </summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    // Demo credentials (same as docker-compose.yml); see the "Credentials (demo only)" section in the README.

    /// <summary>
    /// Host ports on which SQL Server can be reachable, in the order they are tried:
    /// 1434 when Pitstop runs with Docker Compose (see src/docker-compose.yml) and
    /// 30000 when it runs on Kubernetes (the NodePort in src/k8s/sqlserver.yaml).
    /// <see cref="DatabaseCleaner"/> uses the first port that accepts a connection.
    /// </summary>
    public static readonly int[] SqlServerPorts = [1434, 30000];

    /// <summary>
    /// Connect timeout per port, in seconds. Kept short so that trying a port without SQL Server behind it
    /// doesn't slow down the tests much. A closed port is refused immediately anyway.
    /// </summary>
    public const int SqlConnectTimeoutSeconds = 5;

    public static string CreateSqlConnectionString(int port) =>
        $"Server=localhost,{port};User Id=sa;Password=8jkGh47hnDw89H@q8LN2;Encrypt=False;MultipleActiveResultSets=True;Connect Timeout={SqlConnectTimeoutSeconds}";
}