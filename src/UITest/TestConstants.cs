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

    // Demo credentials (same as docker-compose.yml); see the Security section in docs/arc42/08-cross-cutting-concepts.md.

    /// <summary>
    /// Host ports on which PostgreSQL can be reachable, in the order they are tried:
    /// 5433 when Pitstop runs with Docker Compose (see src/docker-compose.yml) and
    /// 30000 when it runs on Kubernetes (the NodePort in src/k8s/postgres.yaml).
    /// <see cref="DatabaseCleaner"/> uses the first port that accepts a connection.
    /// </summary>
    public static readonly int[] PostgresPorts = [5433, 30000];

    /// <summary>
    /// Connect timeout per port, in seconds. Kept short so that trying a port without PostgreSQL behind it
    /// doesn't slow down the tests much. A closed port is refused immediately anyway.
    /// </summary>
    public const int PostgresConnectTimeoutSeconds = 5;

    public static string CreatePostgresConnectionString(int port, string database) =>
        $"Host=localhost;Port={port};Database={database};Username=postgres;Password=8jkGh47hnDw89H@q8LN2;Timeout={PostgresConnectTimeoutSeconds}";
}