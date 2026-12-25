namespace Pitstop.WorkshopManagementAPI.Repositories;

using Pitstop.WorkshopManagementAPI.Repositories.Model;
using Polly.Retry;

public class PostgresWorkshopPlanningEventSourceRepository : IEventSourceRepository<WorkshopPlanning>
{
    private const string DATABASE_NAME = "WorkshopManagementEventStore";

    // Retry for opening a connection during a request: covers a short database hiccup.
    private static readonly ResiliencePipeline _openConnectionPipeline = CreateRetryPipeline(5, TimeSpan.FromSeconds(5));

    private readonly string _connectionString;
    private readonly TimeProvider _timeProvider;

    /// <remarks>
    /// The repository is stateless apart from the connection string, so it is registered as a singleton.
    /// The database is created by <see cref="InitializeDatabaseAsync"/>, which runs once at startup.
    /// </remarks>
    public PostgresWorkshopPlanningEventSourceRepository(string connectionString, TimeProvider timeProvider)
    {
        _connectionString = connectionString;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Create the event store database and its tables if they don't exist. Call once at startup, before requests
    /// are handled. Retries while the database server isn't available yet (e.g. while the containers start).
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
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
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
                    "select * from WorkshopPlanningEvent where Id = @Id order by Version;",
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
    /// Store the new events. They are stored as not published (<c>Published = false</c>): the event store is the
    /// outbox, and <see cref="PostgresWorkshopPlanningOutboxStore"/> hands them to the outbox dispatcher.
    /// </summary>
    /// <remarks>
    /// PostgreSQL aborts a transaction after any error, so every database error in the transaction below ends
    /// the save (rethrown or translated); nothing is caught and continued within the transaction.
    /// </remarks>
    public async Task SaveAsync(string aggregateId, int originalVersion, int newVersion, IEnumerable<Event> newEvents)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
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
                              set CurrentVersion = @NewVersion
                              where Id = @Id
                              and CurrentVersion = @CurrentVersion;",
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
                            "insert into WorkshopPlanning (Id, CurrentVersion) values (@Id, @CurrentVersion)",
                            new { Id = aggregateId, CurrentVersion = newVersion },
                            transaction);
                    }
                    catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
                    {
                        // Another request created the same aggregate (e.g. the first job of a new day) between
                        // the select above and this insert. That's a concurrency conflict, not a server error.
                        // The transaction is aborted by now; disposing it rolls it back.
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
                        @"insert into WorkshopPlanningEvent (Id, Version, Timestamp, MessageType, EventData, Published)
                              values (@Id, @NewVersion, @Timestamp, @MessageType, @EventData, false);",
                        new
                        {
                            Id = aggregateId,
                            NewVersion = eventVersion,
                            // UTC: the outbox dispatcher orders by Timestamp, and local time repeats an hour
                            // when daylight saving time ends. A DateTime with Kind=Utc is sent as timestamptz,
                            // the type of the column.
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

        // create tables
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            await conn.OpenAsync();

            // Identifiers are unquoted, so PostgreSQL stores them in lowercase; the PascalCase is for readability.
            // Timestamp is timestamptz: it is a UTC instant (see SaveAsync) and orders the outbox across aggregates.
            // The partial index keeps the outbox query cheap however large the store gets.
            string sql = @"
                    CREATE TABLE IF NOT EXISTS WorkshopPlanning (
                        Id varchar(50) NOT NULL,
                        CurrentVersion int NOT NULL,
                    PRIMARY KEY(Id));

                    CREATE TABLE IF NOT EXISTS WorkshopPlanningEvent (
                        Id varchar(50) NOT NULL REFERENCES WorkshopPlanning(Id),
                        Version int NOT NULL,
                        Timestamp timestamptz NOT NULL,
                        MessageType varchar(75) NOT NULL,
                        EventData text,
                        Published boolean NOT NULL,
                    PRIMARY KEY(Id, Version));

                    CREATE INDEX IF NOT EXISTS IX_WorkshopPlanningEvent_Unpublished
                        ON WorkshopPlanningEvent (Timestamp, Id, Version)
                        WHERE Published = false;";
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
