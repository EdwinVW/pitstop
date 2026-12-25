using Polly.Retry;

namespace Pitstop.NotificationService.Repositories;

/// <remarks>
/// <para>
/// Identifiers in the SQL are unquoted, so PostgreSQL stores them in lowercase; the PascalCase is for readability.
/// Dapper maps the lowercase columns to the properties case-insensitively.
/// </para>
/// <para>
/// The job start time is a workshop wall-clock time, stored as <c>timestamp</c> (without time zone). Npgsql sends
/// a <see cref="DateTime"/> with <c>Kind=Utc</c> as <c>timestamptz</c>, which PostgreSQL would silently convert
/// with the session time zone, so every time is written through <see cref="AsWallClockTime"/>. Read back, a
/// <c>timestamp</c> has <c>Kind=Unspecified</c>.
/// </para>
/// </remarks>
public class PostgresNotificationRepository : INotificationRepository
{
    private const string DATABASE_NAME = "Notification";
    private const int INIT_MAX_RETRY_ATTEMPTS = 10;
    private static readonly TimeSpan INIT_RETRY_DELAY = TimeSpan.FromSeconds(10);

    private readonly string _connectionString;

    public PostgresNotificationRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>
    /// Create the database and its tables if they don't exist. Call once at startup, before messages are handled.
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
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            return await conn.QueryFirstOrDefaultAsync<Customer>("select * from Customer where CustomerId = @CustomerId",
                new { CustomerId = customerId });
        }
    }

    public async Task RegisterMaintenanceJobAsync(MaintenanceJob job)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            // Idempotent: a redelivered event doesn't fail on the primary key.
            string sql =
                "insert into MaintenanceJob(JobId, LicenseNumber, CustomerId, StartTime, Description) " +
                "values(@JobId, @LicenseNumber, @CustomerId, @StartTime, @Description) " +
                "on conflict (JobId) do nothing;";
            await conn.ExecuteAsync(sql, new
            {
                job.JobId,
                job.LicenseNumber,
                job.CustomerId,
                StartTime = AsWallClockTime(job.StartTime),
                job.Description
            });
        }
    }

    public async Task RegisterCustomerAsync(Customer customer)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            // Idempotent: a redelivered event doesn't fail on the primary key.
            string sql =
                "insert into Customer(CustomerId, Name, TelephoneNumber, EmailAddress) " +
                "values(@CustomerId, @Name, @TelephoneNumber, @EmailAddress) " +
                "on conflict (CustomerId) do nothing;";
            await conn.ExecuteAsync(sql, customer);
        }
    }

    public async Task<IEnumerable<MaintenanceJob>> GetMaintenanceJobsForTodayAsync(DateTime date)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            return await conn.QueryAsync<MaintenanceJob>(
                "select * from MaintenanceJob where StartTime >= @Today and StartTime < @Tomorrow",
                new
                {
                    Today = AsWallClockTime(date.Date),
                    Tomorrow = AsWallClockTime(date.AddDays(1).Date)
                });
        }
    }

    public async Task RemoveMaintenanceJobsAsync(IEnumerable<string> jobIds)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            string sql =
                "delete from MaintenanceJob " +
                "where JobId = @JobId;";
            await conn.ExecuteAsync(sql, jobIds.Select(j => new { JobId = j }));
        }
    }

    /// <summary>
    /// The same date and time with <c>Kind=Unspecified</c>, so Npgsql sends it as <c>timestamp</c>.
    /// </summary>
    /// <remarks>
    /// The start time comes from the MaintenanceJobPlanned event (System.Text.Json gives <c>Kind=Unspecified</c> for
    /// a time without offset, which is what the WebApp sends, but <c>Utc</c> for a time ending in 'Z'); the date for
    /// "today" comes from the DayHasPassed event or <see cref="TimeProvider.GetLocalNow"/> (<c>Unspecified</c>).
    /// Whatever the kind, the value is the wall-clock time to store or compare with, as is.
    /// </remarks>
    private static DateTime AsWallClockTime(DateTime value)
    {
        return DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
    }

    private async Task InitializeDBAsync()
    {
        // PostgreSQL has no 'CREATE DATABASE IF NOT EXISTS': check pg_database on the maintenance database first.
        var maintenanceConnectionString = new NpgsqlConnectionStringBuilder(_connectionString) { Database = "postgres" };
        using (NpgsqlConnection conn = new NpgsqlConnection(maintenanceConnectionString.ConnectionString))
        {
            await conn.OpenAsync();

            bool databaseExists = await conn.ExecuteScalarAsync<bool>(
                "select exists (select 1 from pg_database where datname = @Name);",
                new { Name = DATABASE_NAME });

            if (!databaseExists)
            {
                try
                {
                    // CREATE DATABASE doesn't take parameters; the name is a constant. It is quoted because
                    // database names are case-sensitive and the connection string uses this exact casing.
                    await conn.ExecuteAsync($"CREATE DATABASE \"{DATABASE_NAME}\";");
                }
                catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DuplicateDatabase
                                                       or PostgresErrorCodes.UniqueViolation)
                {
                    // Another instance created the database between the check and the create (two concurrent
                    // creates can also end in a unique violation on pg_database). The database exists, which is
                    // all we need.
                }
            }
        }

        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            await conn.OpenAsync();

            // create tables
            // StartTime is a wall-clock time: timestamp (see the class remarks).
            string sql = "CREATE TABLE IF NOT EXISTS Customer (" +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Name varchar(50) NOT NULL," +
                  "  TelephoneNumber varchar(50)," +
                  "  EmailAddress varchar(50)," +
                  "  PRIMARY KEY(CustomerId));" +

                  "CREATE TABLE IF NOT EXISTS MaintenanceJob (" +
                  "  JobId varchar(50) NOT NULL," +
                  "  LicenseNumber varchar(50) NOT NULL," +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  StartTime timestamp NOT NULL," +
                  "  Description varchar(250) NOT NULL," +
                  "  PRIMARY KEY(JobId));";
            await conn.ExecuteAsync(sql);
        }
    }
}
