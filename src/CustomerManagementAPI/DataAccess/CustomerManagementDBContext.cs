using Polly.Retry;

namespace Pitstop.CustomerManagementAPI.DataAccess;

public class CustomerManagementDBContext : DbContext
{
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
        base.OnModelCreating(builder);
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
