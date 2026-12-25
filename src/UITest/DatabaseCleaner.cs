using Npgsql;

namespace Pitstop.UITest;

/// <summary>
/// Clears all Pitstop databases before each test to ensure a clean state.
/// </summary>
public static class DatabaseCleaner
{
    // PostgreSQL can't query across databases, so the tables are cleared per database, each over its own connection.
    // TRUNCATE of all tables of a database in one statement: foreign keys between them don't get in the way.
    private static readonly (string Database, string Tables)[] _tablesPerDatabase =
    [
        ("CustomerManagement", "customer, outboxmessage"),
        ("Invoicing", "invoice, customer, maintenancejob"),
        ("Notification", "customer, maintenancejob"),
        ("VehicleManagement", "vehicle, outboxmessage"),
        ("WorkshopManagement", "maintenancejob, vehicle, customer"),
        ("WorkshopManagementEventStore", "workshopplanningevent, workshopplanning"),
    ];

    // Host port of the PostgreSQL server that answered first; resolved once per test run.
    private static int? _port;

    public static async Task ClearAllAsync()
    {
        int port = await ResolvePortAsync();

        foreach ((string database, string tables) in _tablesPerDatabase)
        {
            try
            {
                await using var connection = new NpgsqlConnection(TestConstants.CreatePostgresConnectionString(port, database));
                await connection.OpenAsync();
                await using var command = new NpgsqlCommand($"truncate table {tables};", connection);
                await command.ExecuteNonQueryAsync();
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.InvalidCatalogName
                                                   or PostgresErrorCodes.UndefinedTable)
            {
                // The service that owns the database hasn't created it (or its tables) yet: nothing to clear.
            }
        }
        // No delay needed: each truncate has completed (and committed) when ExecuteNonQueryAsync returns.
    }

    /// <summary>
    /// Finds the host port of PostgreSQL. The UI tests run against Docker Compose and against Kubernetes,
    /// which expose PostgreSQL on different host ports (see <see cref="TestConstants.PostgresPorts"/>).
    /// Instead of making the caller configure the environment, this tries the ports in order and remembers
    /// the first one that works, so only the first test in a run pays for a failed attempt.
    /// </summary>
    private static async Task<int> ResolvePortAsync()
    {
        if (_port is not null)
        {
            return _port.Value;
        }

        var errors = new List<string>();
        foreach (int port in TestConstants.PostgresPorts)
        {
            // The maintenance database 'postgres' always exists.
            await using var connection = new NpgsqlConnection(TestConstants.CreatePostgresConnectionString(port, "postgres"));
            try
            {
                await connection.OpenAsync();
                _port = port;
                return port;
            }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
            {
                errors.Add($"localhost:{port}: {ex.Message}");
            }
        }

        throw new InvalidOperationException(
            "Could not connect to PostgreSQL on any of the known ports. Is Pitstop running (Docker Compose or Kubernetes)?" +
            Environment.NewLine + string.Join(Environment.NewLine, errors));
    }
}
