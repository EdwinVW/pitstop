using System.Globalization;
using Polly.Retry;

namespace Pitstop.InvoiceService.Repositories;

public class SqlServerInvoiceRepository : IInvoiceRepository
{
    private const string DATABASE_NAME = "Invoicing";
    private const int INIT_MAX_RETRY_ATTEMPTS = 10;
    private static readonly TimeSpan INIT_RETRY_DELAY = TimeSpan.FromSeconds(10);

    private readonly string _connectionString;

    public SqlServerInvoiceRepository(string connectionString)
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
                "insert into MaintenanceJob(JobId, LicenseNumber, CustomerId, Description, Finished, InvoiceSent) " +
                "values(@JobId, @LicenseNumber, @CustomerId, @Description, 0, 0);";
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
                "insert into Customer(CustomerId, Name, Address, PostalCode, City) " +
                "values(@CustomerId, @Name, @Address, @PostalCode, @City);";
            await conn.ExecuteAsync(sql, customer);
        }
    }

    public async Task MarkMaintenanceJobAsFinished(string jobId, DateTime startTime, DateTime endTime)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            string query =
                "update MaintenanceJob " +
                "set StartTime = @StartTime, " +
                "    EndTime = @EndTime, " +
                "    Finished = 1 " +
                "where JobId = @JobId";
            await conn.ExecuteAsync(query, new { JobId = jobId, StartTime = startTime, EndTime = endTime });
        }
    }

    public async Task<IEnumerable<MaintenanceJob>> GetMaintenanceJobsToBeInvoicedAsync()
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            string query =
                "select * from MaintenanceJob " +
                "where Finished = 1 " +
                "and InvoiceSent = 0";
            return await conn.QueryAsync<MaintenanceJob>(query);
        }
    }

    public async Task RegisterInvoiceAsync(Invoice invoice)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            await conn.OpenAsync();

            // The invoice and the jobs it covers are stored in one transaction: either the jobs are
            // invoiced (and the invoice will be sent), or nothing changed and they're picked up again tomorrow.
            using (var transaction = conn.BeginTransaction())
            {
                string sql =
                    "insert into Invoice(InvoiceId, InvoiceDate, CustomerId, Amount, Specification, JobIds, Sent) " +
                    "values(@InvoiceId, @InvoiceDate, @CustomerId, @Amount, @Specification, @JobIds, 0);";
                await conn.ExecuteAsync(sql, invoice, transaction);

                // InvoiceSent means "covered by an invoice"; whether the invoice mail went out is Invoice.Sent.
                var jobIds = invoice.JobIds.Split('|').Select(jobId => new { JobId = jobId });
                sql =
                    "update MaintenanceJob " +
                    "set InvoiceSent = 1 " +
                    "where JobId = @JobId ";
                await conn.ExecuteAsync(sql, jobIds, transaction);

                transaction.Commit();
            }
        }
    }

    public async Task<IEnumerable<Invoice>> GetUnsentInvoicesAsync()
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            return await conn.QueryAsync<Invoice>("select * from Invoice where Sent = 0");
        }
    }

    public async Task MarkInvoiceAsSentAsync(string invoiceId)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            await conn.ExecuteAsync("update Invoice set Sent = 1 where InvoiceId = @InvoiceId",
                new { InvoiceId = invoiceId });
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

        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            await conn.OpenAsync();

            // create tables
            // Ids are ASCII (GUIDs, license numbers), so they stay varchar. Text entered by people is nvarchar.
            string sql = "IF OBJECT_ID('Customer') IS NULL " +
                  "CREATE TABLE Customer (" +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Name nvarchar(50) NOT NULL," +
                  "  Address nvarchar(50)," +
                  "  PostalCode nvarchar(50)," +
                  "  City nvarchar(50)," +
                  "  PRIMARY KEY(CustomerId));" +

                  "IF OBJECT_ID('MaintenanceJob') IS NULL " +
                  "CREATE TABLE MaintenanceJob (" +
                  "  JobId varchar(50) NOT NULL," +
                  "  LicenseNumber varchar(50) NOT NULL," +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Description nvarchar(250) NOT NULL," +
                  "  StartTime datetime2 NULL," +
                  "  EndTime datetime2 NULL," +
                  "  Finished bit NOT NULL," +
                  "  InvoiceSent bit NOT NULL," +
                  "  PRIMARY KEY(JobId));" +

                  "IF OBJECT_ID('Invoice') IS NULL " +
                  "CREATE TABLE Invoice (" +
                  "  InvoiceId varchar(50) NOT NULL," +
                  "  InvoiceDate datetime2 NOT NULL," +
                  "  CustomerId varchar(50) NOT NULL," +
                  "  Amount decimal(18,2) NOT NULL," +
                  "  Specification nvarchar(max)," +
                  "  JobIds varchar(max)," +
                  "  Sent bit NOT NULL," +
                  "  PRIMARY KEY(InvoiceId));";
            await conn.ExecuteAsync(sql);

            // Upgrade databases created by an earlier version. Every statement checks the current
            // definition first, so this is a no-op once the database is up to date.
            sql =
                  // Amount was decimal(5,2) (max 999.99).
                  "IF EXISTS (SELECT 1 FROM sys.columns " +
                  "  WHERE object_id = OBJECT_ID('Invoice') AND name = 'Amount' AND precision < 18) " +
                  "ALTER TABLE Invoice ALTER COLUMN Amount decimal(18,2) NOT NULL;" +

                  // Sent didn't exist. Existing invoices were sent before they were stored, so they default to 1.
                  "IF COL_LENGTH('Invoice', 'Sent') IS NULL " +
                  "ALTER TABLE Invoice ADD Sent bit NOT NULL CONSTRAINT DF_Invoice_Sent DEFAULT 1;" +

                  // Text entered by people becomes Unicode; the deprecated 'text' type is replaced.
                  AlterColumnType("Invoice", "Specification", "nvarchar", -1, nullable: true) +
                  AlterColumnType("Customer", "Name", "nvarchar", 50, nullable: false) +
                  AlterColumnType("Customer", "Address", "nvarchar", 50, nullable: true) +
                  AlterColumnType("Customer", "PostalCode", "nvarchar", 50, nullable: true) +
                  AlterColumnType("Customer", "City", "nvarchar", 50, nullable: true) +
                  AlterColumnType("MaintenanceJob", "Description", "nvarchar", 250, nullable: false) +

                  // JobIds was varchar(250): room for only 6 pipe-separated job ids.
                  AlterColumnType("Invoice", "JobIds", "varchar", -1, nullable: true);
            await conn.ExecuteAsync(sql);
        }
    }

    /// <summary>
    /// SQL that changes the column to the target type, unless it already has that type and length.
    /// </summary>
    /// <param name="maxLength">Maximum length in characters, -1 for (max).</param>
    private static string AlterColumnType(string table, string column, string dataType, int maxLength,
        bool nullable)
    {
        string length = maxLength == -1 ? "max" : maxLength.ToString(CultureInfo.InvariantCulture);
        return
            $"IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS " +
            $"  WHERE TABLE_NAME = '{table}' AND COLUMN_NAME = '{column}' " +
            $"  AND NOT (DATA_TYPE = '{dataType}' AND CHARACTER_MAXIMUM_LENGTH = {maxLength})) " +
            $"ALTER TABLE {table} ALTER COLUMN {column} {dataType}({length}) {(nullable ? "NULL" : "NOT NULL")};";
    }
}
