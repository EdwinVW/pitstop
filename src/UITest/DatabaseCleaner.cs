using Microsoft.Data.SqlClient;

namespace Pitstop.UITest;

/// <summary>
/// Clears all Pitstop databases before each test to ensure a clean state.
/// SQL statements match src/scripts/ClearDatabases.sql.
/// </summary>
public static class DatabaseCleaner
{
  // Delete order is important: child rows before parent rows to avoid FK violations.
  private static readonly string[] _deleteStatements =
  [
        "IF DB_ID('CustomerManagement') IS NOT NULL delete from CustomerManagement.dbo.Customer",
        "IF OBJECT_ID('CustomerManagement.dbo.OutboxMessage') IS NOT NULL delete from CustomerManagement.dbo.OutboxMessage",

        "IF DB_ID('Invoicing') IS NOT NULL delete from Invoicing.dbo.Invoice",
        "IF DB_ID('Invoicing') IS NOT NULL delete from Invoicing.dbo.Customer",
        "IF DB_ID('Invoicing') IS NOT NULL delete from Invoicing.dbo.MaintenanceJob",

        "IF DB_ID('Notification') IS NOT NULL delete from Notification.dbo.Customer",
        "IF DB_ID('Notification') IS NOT NULL delete from Notification.dbo.MaintenanceJob",

        "IF DB_ID('VehicleManagement') IS NOT NULL delete from VehicleManagement.dbo.Vehicle",
        "IF OBJECT_ID('VehicleManagement.dbo.OutboxMessage') IS NOT NULL delete from VehicleManagement.dbo.OutboxMessage",

        "IF DB_ID('WorkshopManagement') IS NOT NULL delete from WorkshopManagement.dbo.MaintenanceJob",
        "IF DB_ID('WorkshopManagement') IS NOT NULL delete from WorkshopManagement.dbo.Vehicle",
        "IF DB_ID('WorkshopManagement') IS NOT NULL delete from WorkshopManagement.dbo.Customer",

        "IF DB_ID('WorkshopManagementEventStore') IS NOT NULL delete from WorkshopManagementEventStore.dbo.WorkshopPlanningEvent",
        "IF DB_ID('WorkshopManagementEventStore') IS NOT NULL delete from WorkshopManagementEventStore.dbo.WorkshopPlanning",
    ];

  // Connection string of the SQL Server that answered first; resolved once per test run.
  private static string? _connectionString;

  public static async Task ClearAllAsync()
  {
      await using var connection = await OpenConnectionAsync();

      foreach (var sql in _deleteStatements)
      {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
      }
      // No delay needed: each delete has completed (and committed) when ExecuteNonQueryAsync returns.
  }

  /// <summary>
  /// Opens a connection to SQL Server. The UI tests run against Docker Compose and against Kubernetes,
  /// which expose SQL Server on different host ports (see <see cref="TestConstants.SqlServerPorts"/>).
  /// Instead of making the caller configure the environment, this tries the ports in order and remembers
  /// the first one that works, so only the first test in a run pays for a failed attempt.
  /// </summary>
  private static async Task<SqlConnection> OpenConnectionAsync()
  {
      if (_connectionString is not null)
      {
          var knownConnection = new SqlConnection(_connectionString);
          await knownConnection.OpenAsync();
          return knownConnection;
      }

      var errors = new List<string>();
      foreach (var port in TestConstants.SqlServerPorts)
      {
          var connectionString = TestConstants.CreateSqlConnectionString(port);
          var connection = new SqlConnection(connectionString);
          try
          {
              await connection.OpenAsync();
              _connectionString = connectionString;
              return connection;
          }
          catch (SqlException ex)
          {
              await connection.DisposeAsync();
              errors.Add($"localhost,{port}: {ex.Message}");
          }
      }

      throw new InvalidOperationException(
          "Could not connect to SQL Server on any of the known ports. Is Pitstop running (Docker Compose or Kubernetes)?" +
          Environment.NewLine + string.Join(Environment.NewLine, errors));
  }
}
