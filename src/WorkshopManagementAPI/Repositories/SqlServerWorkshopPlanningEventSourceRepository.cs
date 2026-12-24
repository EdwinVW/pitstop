namespace Pitstop.WorkshopManagementAPI.Repositories;

using Pitstop.WorkshopManagementAPI.Repositories.Model;
using Polly.Retry;

public class SqlServerWorkshopPlanningEventSourceRepository : IEventSourceRepository<WorkshopPlanning>
{
    private const string DATABASE_NAME = "WorkshopManagementEventStore";
    private const int SQL_UNIQUE_CONSTRAINT_VIOLATION = 2627;
    private const int SQL_UNIQUE_INDEX_VIOLATION = 2601;

    // Retry for opening a connection during a request: covers a short database hiccup.
    private static readonly ResiliencePipeline _openConnectionPipeline = CreateRetryPipeline(5, TimeSpan.FromSeconds(5));

    private readonly string _connectionString;
    private readonly TimeProvider _timeProvider;

    /// <remarks>
    /// The repository is stateless apart from the connection string, so it is registered as a singleton.
    /// The database is created by <see cref="InitializeDatabaseAsync"/>, which runs once at startup.
    /// </remarks>
    public SqlServerWorkshopPlanningEventSourceRepository(string connectionString, TimeProvider timeProvider)
    {
        _connectionString = connectionString;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Create or upgrade the event store database. Call once at startup, before requests are handled.
    /// Retries while the database server isn't available yet (e.g. while the containers start).
    /// </summary>
    public async Task InitializeDatabaseAsync(CancellationToken cancellationToken = default)
    {
        Log.Information("Initialize Database");
        await CreateRetryPipeline(10, TimeSpan.FromSeconds(10))
            .ExecuteAsync(async _ => await CreateDatabaseAsync(), cancellationToken);
    }

    public async Task<WorkshopPlanning> GetByIdAsync(string aggregateId)
    {
        WorkshopPlanning planning = null;
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            // get aggregate
            await _openConnectionPipeline.ExecuteAsync(async token => await conn.OpenAsync(token));

            var aggregate = await conn
                   .QuerySingleOrDefaultAsync<Aggregate>(
                       "select * from WorkshopPlanning where Id = @Id",
                       new { Id = aggregateId });

            if (aggregate == null)
            {
                return null;
            }

            // get events
            IEnumerable<AggregateEvent> aggregateEvents = await conn
                .QueryAsync<AggregateEvent>(
                    "select * from WorkshopPlanningEvent where Id = @Id order by [Version];",
                    new { Id = aggregateId });

            List<Event> events = new List<Event>();
            foreach (var aggregateEvent in aggregateEvents)
            {
                events.Add(EventStoreSerializer.Deserialize(aggregateEvent.MessageType, aggregateEvent.EventData));
            }
            planning = new WorkshopPlanning(DateTime.ParseExact(aggregateId, "yyyy-MM-dd", CultureInfo.InvariantCulture), events);
        }
        return planning;
    }

    /// <summary>
    /// Store the new events. They are stored as not published (<c>Published = 0</c>): the event store is the
    /// outbox, and <see cref="SqlServerWorkshopPlanningOutboxStore"/> hands them to the outbox dispatcher.
    /// </summary>
    public async Task SaveAsync(string aggregateId, int originalVersion, int newVersion, IEnumerable<Event> newEvents)
    {
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            // update eventstore
            await _openConnectionPipeline.ExecuteAsync(async token => await conn.OpenAsync(token));

            using (var transaction = conn.BeginTransaction())
            {
                // store aggregate
                int affectedRows = 0;
                var aggregate = await conn
                    .QuerySingleOrDefaultAsync<Aggregate>(
                        "select * from WorkshopPlanning where Id = @Id",
                        new { Id = aggregateId },
                        transaction);

                if (aggregate != null)
                {
                    // update existing aggregate
                    affectedRows = await conn.ExecuteAsync(
                        @"update WorkshopPlanning
                              set [CurrentVersion] = @NewVersion
                              where [Id] = @Id
                              and [CurrentVersion] = @CurrentVersion;",
                        new
                        {
                            Id = aggregateId,
                            NewVersion = newVersion,
                            CurrentVersion = originalVersion
                        },
                        transaction);
                }
                else
                {
                    // insert new aggregate
                    try
                    {
                        affectedRows = await conn.ExecuteAsync(
                            "insert WorkshopPlanning ([Id], [CurrentVersion]) values (@Id, @CurrentVersion)",
                            new { Id = aggregateId, CurrentVersion = newVersion },
                            transaction);
                    }
                    catch (SqlException ex) when (ex.Number is SQL_UNIQUE_CONSTRAINT_VIOLATION or SQL_UNIQUE_INDEX_VIOLATION)
                    {
                        // Another request created the same aggregate (e.g. the first job of a new day) between
                        // the select above and this insert. That's a concurrency conflict, not a server error.
                        // Disposing the transaction rolls it back.
                        throw new ConcurrencyException(
                            $"Aggregate {aggregateId} was created by another request.", ex);
                    }
                }

                // check concurrency
                if (affectedRows == 0)
                {
                    transaction.Rollback();
                    throw new ConcurrencyException();
                }

                // store events (unpublished, in the same transaction as the aggregate)
                int eventVersion = originalVersion;
                foreach (var e in newEvents)
                {
                    eventVersion++;
                    await conn.ExecuteAsync(
                        @"insert WorkshopPlanningEvent ([Id], [Version], [Timestamp], [MessageType], [EventData], [Published])
                              values (@Id, @NewVersion, @Timestamp, @MessageType, @EventData, 0);",
                        new
                        {
                            Id = aggregateId,
                            NewVersion = eventVersion,
                            // UTC: the outbox dispatcher orders by Timestamp, and local time repeats an hour
                            // when daylight saving time ends.
                            Timestamp = _timeProvider.GetUtcNow().UtcDateTime,
                            MessageType = e.MessageType,
                            EventData = EventStoreSerializer.Serialize(e)
                        }, transaction);
                }

                // commit
                transaction.Commit();
            }
        }
    }

    private async Task CreateDatabaseAsync()
    {
        // init db
        var masterConnectionString = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" };
        using (SqlConnection conn = new SqlConnection(masterConnectionString.ConnectionString))
        {
            await conn.OpenAsync();

            // create database
            string sql = $"IF NOT EXISTS(SELECT * FROM master.sys.databases WHERE name='{DATABASE_NAME}') CREATE DATABASE {DATABASE_NAME};";
            await conn.ExecuteAsync(sql);
        }

        // create tables
        using (SqlConnection conn = new SqlConnection(_connectionString))
        {
            await conn.OpenAsync();

            string sql = @" 
                    if OBJECT_ID('WorkshopPlanning') IS NULL 
                    CREATE TABLE WorkshopPlanning (
                        [Id] varchar(50) NOT NULL,
                        [CurrentVersion] int NOT NULL,
                    PRIMARY KEY([Id]));
                   
                    if OBJECT_ID('WorkshopPlanningEvent') IS NULL
                    CREATE TABLE WorkshopPlanningEvent (
                        [Id] varchar(50) NOT NULL REFERENCES WorkshopPlanning([Id]),
                        [Version] int NOT NULL,
                        [Timestamp] datetime2(7) NOT NULL,
                        [MessageType] varchar(75) NOT NULL,
                        [EventData] nvarchar(max),
                    PRIMARY KEY([Id], [Version]));";
            await conn.ExecuteAsync(sql);

            // Upgrade event stores created by an earlier version: 'text' is deprecated and not Unicode.
            // No-op once the column is nvarchar.
            sql = @"
                    IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
                        WHERE TABLE_NAME = 'WorkshopPlanningEvent' AND COLUMN_NAME = 'EventData' AND DATA_TYPE <> 'nvarchar')
                    ALTER TABLE WorkshopPlanningEvent ALTER COLUMN [EventData] nvarchar(max) NULL;";
            await conn.ExecuteAsync(sql);

            // Outbox marker. Existing events get 1 (WITH VALUES): they were published (or lost) by an earlier
            // version, and publishing the whole history again would make consumers process old events a second
            // time. New events are inserted with 0 explicitly. No-op once the column exists.
            sql = @"
                    IF COL_LENGTH('WorkshopPlanningEvent', 'Published') IS NULL
                    ALTER TABLE WorkshopPlanningEvent
                        ADD [Published] bit NOT NULL CONSTRAINT DF_WorkshopPlanningEvent_Published DEFAULT 1 WITH VALUES;";
            await conn.ExecuteAsync(sql);

            // A separate batch: SQL Server compiles a batch as a whole, so it can't reference the column that the
            // previous statement adds. The filtered index keeps the outbox query cheap however large the store gets.
            sql = @"
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_WorkshopPlanningEvent_Unpublished')
                    CREATE INDEX IX_WorkshopPlanningEvent_Unpublished
                        ON WorkshopPlanningEvent ([Timestamp], [Id], [Version])
                        WHERE [Published] = 0;";
            await conn.ExecuteAsync(sql);
        }
    }

    private static ResiliencePipeline CreateRetryPipeline(int maxRetryAttempts, TimeSpan delay)
    {
        return new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = maxRetryAttempts,
                Delay = delay,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    Log.Error(args.Outcome.Exception, "Error connecting to DB. Retrying in {Delay}.", delay);
                    return default;
                }
            })
            .Build();
    }
}