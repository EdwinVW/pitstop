using Microsoft.EntityFrameworkCore.Metadata;
using Polly.Retry;

namespace Pitstop.CustomerManagementAPI.DataAccess;

public class CustomerManagementDBContext : DbContext
{
    private const string TIMESTAMP_WITHOUT_TIME_ZONE = "timestamp without time zone";
    private const string TIMESTAMP_WITH_TIME_ZONE = "timestamp with time zone";
    private const int MIGRATE_MAX_RETRY_ATTEMPTS = 10;
    private static readonly TimeSpan MIGRATE_RETRY_DELAY = TimeSpan.FromSeconds(10);

    public CustomerManagementDBContext(DbContextOptions<CustomerManagementDBContext> options) : base(options)
    {

    }

    public DbSet<Customer> Customers { get; set; }

    /// <summary>
    /// Transactional outbox: events stored in the same SaveChanges as the data, published by the outbox dispatcher.
    /// </summary>
    public DbSet<OutboxMessage> OutboxMessages { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Customer>().HasKey(m => m.CustomerId);
        builder.Entity<Customer>().ToTable("Customer");

        builder.Entity<OutboxMessage>().HasKey(m => m.Sequence);
        builder.Entity<OutboxMessage>().ToTable("OutboxMessage");
        builder.Entity<OutboxMessage>().Property(m => m.MessageType).HasMaxLength(100).IsRequired();
        builder.Entity<OutboxMessage>().Property(m => m.Data).IsRequired();
        // CreatedAt is set with DateTime.UtcNow: a UTC instant.
        builder.Entity<OutboxMessage>().Property(m => m.CreatedAt).HasColumnType(TIMESTAMP_WITH_TIME_ZONE);
        base.OnModelCreating(builder);

        UseLowercaseNames(builder);
    }

    /// <summary>
    /// <c>DateTime</c> properties are mapped to <c>timestamp without time zone</c> by default. Npgsql only writes a
    /// <c>DateTime</c> with <c>Kind=Utc</c> to <c>timestamp with time zone</c> and any other <c>Kind</c> to
    /// <c>timestamp without time zone</c> (a mismatch throws), so every column states which of the two it holds:
    /// wall-clock times use the default, UTC instants are mapped to <c>timestamp with time zone</c> explicitly.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveColumnType(TIMESTAMP_WITHOUT_TIME_ZONE);
        configurationBuilder.Properties<DateTime?>().HaveColumnType(TIMESTAMP_WITHOUT_TIME_ZONE);
    }

    /// <summary>
    /// Use lowercase names (without separators) for all tables, columns, keys, foreign keys and indexes.
    /// EF Core quotes names in its SQL, PostgreSQL folds unquoted names in hand-written SQL to lowercase:
    /// with lowercase names, both <c>"customer"</c> and <c>select * from Customer</c> refer to the same table.
    /// </summary>
    /// <remarks>
    /// Every service has its own copy of this method on purpose: each service owns its persistence.
    /// </remarks>
    private static void UseLowercaseNames(ModelBuilder builder)
    {
        foreach (IMutableEntityType entityType in builder.Model.GetEntityTypes())
        {
            // The table name goes first: the default key, foreign key and index names are derived from it.
            entityType.SetTableName(entityType.GetTableName().ToLowerInvariant());

            foreach (IMutableProperty property in entityType.GetProperties())
            {
                property.SetColumnName(property.GetColumnName().ToLowerInvariant());
            }
            foreach (IMutableKey key in entityType.GetKeys())
            {
                key.SetName(key.GetName().ToLowerInvariant());
            }
            foreach (IMutableForeignKey foreignKey in entityType.GetForeignKeys())
            {
                foreignKey.SetConstraintName(foreignKey.GetConstraintName().ToLowerInvariant());
            }
            foreach (IMutableIndex index in entityType.GetIndexes())
            {
                index.SetDatabaseName(index.GetDatabaseName().ToLowerInvariant());
            }
        }
    }

    /// <summary>
    /// Apply the database migrations. Runs once at startup; retries while the database server isn't available yet.
    /// </summary>
    public async Task MigrateDBAsync(CancellationToken cancellationToken = default)
    {
        var retryPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = MIGRATE_MAX_RETRY_ATTEMPTS,
                Delay = MIGRATE_RETRY_DELAY,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    Log.Error(args.Outcome.Exception, "Error migrating the database. Retrying in {Delay}.",
                        MIGRATE_RETRY_DELAY);
                    return default;
                }
            })
            .Build();

        await retryPipeline.ExecuteAsync(async token => await Database.MigrateAsync(token), cancellationToken);
    }
}
