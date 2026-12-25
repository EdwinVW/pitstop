using Polly.Retry;

namespace Pitstop.InvoiceService.Repositories;

/// <remarks>
/// <para>
/// Identifiers in the SQL are unquoted, so PostgreSQL stores them in lowercase; the PascalCase is for readability.
/// Dapper maps the lowercase columns to the properties case-insensitively.
/// </para>
/// <para>
/// The times (job start/end, invoice date) are workshop wall-clock times, stored as <c>timestamp</c> (without
/// time zone). Npgsql sends a <see cref="DateTime"/> with <c>Kind=Utc</c> as <c>timestamptz</c>, which PostgreSQL
/// would silently convert with the session time zone, so every time is written through
/// <see cref="AsWallClockTime"/>. Read back, a <c>timestamp</c> has <c>Kind=Unspecified</c>.
/// </para>
/// </remarks>
public class PostgresInvoiceRepository : IInvoiceRepository
{
    private const string DATABASE_NAME = "Invoicing";
    private const int INIT_MAX_RETRY_ATTEMPTS = 10;
    private static readonly TimeSpan INIT_RETRY_DELAY = TimeSpan.FromSeconds(10);

    private readonly string _connectionString;

    public PostgresInvoiceRepository(string connectionString)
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
                    Log.Error(args.Outcome.Exception, "Error connecting to DB. Retrying in {Delay}.",
                        INIT_RETRY_DELAY);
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
                "insert into MaintenanceJob(JobId, LicenseNumber, CustomerId, Description, Finished, InvoiceSent) " +
                "values(@JobId, @LicenseNumber, @CustomerId, @Description, false, false) " +
                "on conflict (JobId) do nothing;";
            await conn.ExecuteAsync(sql, job);
        }
    }

    public async Task RegisterCustomerAsync(Customer customer)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            // Idempotent: a redelivered event doesn't fail on the primary key.
            string sql =
                "insert into Customer(CustomerId, Name, Address, PostalCode, City) " +
                "values(@CustomerId, @Name, @Address, @PostalCode, @City) " +
                "on conflict (CustomerId) do nothing;";
            await conn.ExecuteAsync(sql, customer);
        }
    }

    public async Task MarkMaintenanceJobAsFinished(string jobId, DateTime startTime, DateTime endTime)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            string query =
                "update MaintenanceJob " +
                "set StartTime = @StartTime, " +
                "    EndTime = @EndTime, " +
                "    Finished = true " +
                "where JobId = @JobId";
            await conn.ExecuteAsync(query, new
            {
                JobId = jobId,
                StartTime = AsWallClockTime(startTime),
                EndTime = AsWallClockTime(endTime)
            });
        }
    }

    public async Task<IEnumerable<MaintenanceJob>> GetMaintenanceJobsToBeInvoicedAsync()
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            string query =
                "select * from MaintenanceJob " +
                "where Finished = true " +
                "and InvoiceSent = false";
            return await conn.QueryAsync<MaintenanceJob>(query);
        }
    }

    public async Task RegisterInvoiceAsync(Invoice invoice)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            await conn.OpenAsync();

            // The invoice and the jobs it covers are stored in one transaction: either the jobs are
            // invoiced (and the invoice will be sent), or nothing changed and they're picked up again tomorrow.
            // Any error aborts the transaction and is rethrown; disposing the transaction rolls it back.
            using (var transaction = conn.BeginTransaction())
            {
                string sql =
                    "insert into Invoice(InvoiceId, InvoiceDate, CustomerId, Amount, Specification, JobIds, Sent) " +
                    "values(@InvoiceId, @InvoiceDate, @CustomerId, @Amount, @Specification, @JobIds, false);";
                await conn.ExecuteAsync(sql, new
                {
                    invoice.InvoiceId,
                    InvoiceDate = AsWallClockTime(invoice.InvoiceDate),
                    invoice.CustomerId,
                    invoice.Amount,
                    invoice.Specification,
                    invoice.JobIds
                }, transaction);

                // InvoiceSent means "covered by an invoice"; whether the invoice mail went out is Invoice.Sent.
                var jobIds = invoice.JobIds.Split('|').Select(jobId => new { JobId = jobId });
                sql =
                    "update MaintenanceJob " +
                    "set InvoiceSent = true " +
                    "where JobId = @JobId ";
                await conn.ExecuteAsync(sql, jobIds, transaction);

                transaction.Commit();
            }
        }
    }

    public async Task<IEnumerable<Invoice>> GetUnsentInvoicesAsync()
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            return await conn.QueryAsync<Invoice>("select * from Invoice where Sent = false");
        }
    }

    public async Task MarkInvoiceAsSentAsync(string invoiceId)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            await conn.ExecuteAsync("update Invoice set Sent = true where InvoiceId = @InvoiceId",
                new { InvoiceId = invoiceId });
        }
    }

    /// <summary>
    /// The same date and time with <c>Kind=Unspecified</c>, so Npgsql sends it as <c>timestamp</c>.
    /// </summary>
    /// <remarks>
    /// The times come from events (System.Text.Json gives <c>Kind=Unspecified</c> for a time without offset, which
    /// is what the WebApp sends, but <c>Utc</c> for a time ending in 'Z') and from <see cref="TimeProvider.GetLocalNow"/>
    /// (<c>Unspecified</c>). Whatever the kind, the value is the wall-clock time to store, as is.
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
            // StartTime, EndTime and InvoiceDate are wall-clock times: timestamp (see the class remarks).
            string sql = "CREATE TABLE IF NOT EXISTS Customer (" +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Name varchar(50) NOT NULL," +
                  "  Address varchar(50)," +
                  "  PostalCode varchar(50)," +
                  "  City varchar(50)," +
                  "  PRIMARY KEY(CustomerId));" +

                  "CREATE TABLE IF NOT EXISTS MaintenanceJob (" +
                  "  JobId varchar(50) NOT NULL," +
                  "  LicenseNumber varchar(50) NOT NULL," +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Description varchar(250) NOT NULL," +
                  "  StartTime timestamp NULL," +
                  "  EndTime timestamp NULL," +
                  "  Finished boolean NOT NULL," +
                  "  InvoiceSent boolean NOT NULL," +
                  "  PRIMARY KEY(JobId));" +

                  "CREATE TABLE IF NOT EXISTS Invoice (" +
                  "  InvoiceId varchar(50) NOT NULL," +
                  "  InvoiceDate timestamp NOT NULL," +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Amount numeric(18,2) NOT NULL," +
                  "  Specification text," +
                  "  JobIds text," +
                  "  Sent boolean NOT NULL," +
                  "  PRIMARY KEY(InvoiceId));";
            await conn.ExecuteAsync(sql);
        }
    }
}
