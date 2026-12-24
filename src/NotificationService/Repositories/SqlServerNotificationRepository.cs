using Polly.Retry;

namespace Pitstop.NotificationService.Repositories;

public class SqlServerNotificationRepository : INotificationRepository
{
    private const string DATABASE_NAME = "Notification";
    private const int INIT_MAX_RETRY_ATTEMPTS = 10;
    private static readonly TimeSpan INIT_RETRY_DELAY = TimeSpan.FromSeconds(10);

    private readonly string _connectionString;

    public SqlServerNotificationRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>
    /// Create or upgrade the database. Call once at startup, before messages are handled.
    /// Retries while the database server isn't available yet (e.g. while the containers start).
    /// </summary>
    public async Task InitializeDatabaseAsync(CancellationToken cancellationToken = default)
    {
        Log.Information("Initialize Database");

        var retryPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = INIT_MAX_RETRY_ATTEMPTS,
                Delay = INIT_RETRY_DELAY,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    Log.Error(args.Outcome.Exception, "Error connecting to DB. Retrying in {Delay}.", INIT_RETRY_DELAY);
                    return default;
                }
            })
            .Build();

        await retryPipeline.ExecuteAsync(async _ => await InitializeDBAsync(), cancellationToken);
    }

    public async Task<Customer> GetCustomerAsync(string customerId)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            return await conn.QueryFirstOrDefaultAsync<Customer>("select * from Customer where CustomerId = @CustomerId",
                new { CustomerId = customerId });
        }
    }

    public async Task RegisterMaintenanceJobAsync(MaintenanceJob job)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            // Idempotent: a redelivered event doesn't fail on the primary key.
            string sql =
                "if not exists (select 1 from MaintenanceJob where JobId = @JobId) " +
                "insert into MaintenanceJob(JobId, LicenseNumber, CustomerId, StartTime, Description) " +
                "values(@JobId, @LicenseNumber, @CustomerId, @StartTime, @Description);";
            await conn.ExecuteAsync(sql, job);
        }
    }

    public async Task RegisterCustomerAsync(Customer customer)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            // Idempotent: a redelivered event doesn't fail on the primary key.
            string sql =
                "if not exists (select 1 from Customer where CustomerId = @CustomerId) " +
                "insert into Customer(CustomerId, Name, TelephoneNumber, EmailAddress) " +
                "values(@CustomerId, @Name, @TelephoneNumber, @EmailAddress);";
            await conn.ExecuteAsync(sql, customer);
        }
    }

    public async Task<IEnumerable<MaintenanceJob>> GetMaintenanceJobsForTodayAsync(DateTime date)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            return await conn.QueryAsync<MaintenanceJob>(
                "select * from MaintenanceJob where StartTime >= @Today and StartTime < @Tomorrow",
                new { Today = date.Date, Tomorrow = date.AddDays(1).Date });
        }
    }

    public async Task RemoveMaintenanceJobsAsync(IEnumerable<string> jobIds)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            string sql =
                "delete MaintenanceJob " +
                "where JobId = @JobId;";
            await conn.ExecuteAsync(sql, jobIds.Select(j => new { JobId = j }));
        }
    }

    private async Task InitializeDBAsync()
    {
        var masterConnectionString = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" };
        using (SqlConnection conn = new SqlConnection(masterConnectionString.ConnectionString))
        {
            await conn.OpenAsync();

            // create database
            string sql =
                $"IF NOT EXISTS(SELECT * FROM master.sys.databases WHERE name='{DATABASE_NAME}') CREATE DATABASE {DATABASE_NAME};";

            await conn.ExecuteAsync(sql);
        }

        // create tables
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            await conn.OpenAsync();

            // create tables
            // Ids are ASCII (GUIDs, license numbers), so they stay varchar. Text entered by people is nvarchar.
            string sql = "IF OBJECT_ID('Customer') IS NULL " +
                  "CREATE TABLE Customer (" +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Name nvarchar(50) NOT NULL," +
                  "  TelephoneNumber varchar(50)," +
                  "  EmailAddress nvarchar(50)," +
                  "  PRIMARY KEY(CustomerId));" +

                  "IF OBJECT_ID('MaintenanceJob') IS NULL " +
                  "CREATE TABLE MaintenanceJob (" +
                  "  JobId varchar(50) NOT NULL," +
                  "  LicenseNumber varchar(50) NOT NULL," +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  StartTime datetime2 NOT NULL," +
                  "  Description nvarchar(250) NOT NULL," +
                  "  PRIMARY KEY(JobId));";
            await conn.ExecuteAsync(sql);

            // Upgrade databases created by an earlier version (varchar columns for text entered by people).
            // Every statement checks the current definition first, so this is a no-op once up to date.
            sql = AlterColumnType("Customer", "Name", "nvarchar", 50, nullable: false) +
                  AlterColumnType("Customer", "EmailAddress", "nvarchar", 50, nullable: true) +
                  AlterColumnType("MaintenanceJob", "Description", "nvarchar", 250, nullable: false);
            await conn.ExecuteAsync(sql);
        }
    }

    /// <summary>
    /// SQL that changes the column to the target type, unless it already has that type and length.
    /// </summary>
    /// <param name="maxLength">Maximum length in characters, -1 for (max).</param>
    private static string AlterColumnType(string table, string column, string dataType, int maxLength, bool nullable)
    {
        string length = maxLength == -1 ? "max" : maxLength.ToString(CultureInfo.InvariantCulture);
        return
            $"IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS " +
            $"  WHERE TABLE_NAME = '{table}' AND COLUMN_NAME = '{column}' " +
            $"  AND NOT (DATA_TYPE = '{dataType}' AND CHARACTER_MAXIMUM_LENGTH = {maxLength})) " +
            $"ALTER TABLE {table} ALTER COLUMN {column} {dataType}({length}) {(nullable ? "NULL" : "NOT NULL")};";
    }
}