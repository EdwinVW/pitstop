using Polly.Retry;

namespace Pitstop.WorkshopManagementEventHandler.DataAccess;

public static class DBInitializer
{
    private const int MAX_RETRY_ATTEMPTS = 5;
    private static readonly TimeSpan RETRY_DELAY = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Apply the database migrations. Runs once at startup, before messages are handled.
    /// Retries while the database server isn't available yet (e.g. while the containers start).
    /// </summary>
    public static async Task InitializeAsync(IDbContextFactory<WorkshopManagementDBContext> dbContextFactory,
        CancellationToken cancellationToken = default)
    {
        Log.Information("Ensure WorkshopManagement Database");

        var retryPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = MAX_RETRY_ATTEMPTS,
                Delay = RETRY_DELAY,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    Log.Error(args.Outcome.Exception, "Error connecting to DB. Retrying in {Delay}.", RETRY_DELAY);
                    return default;
                }
            })
            .Build();

        await retryPipeline.ExecuteAsync(async token =>
        {
            await using var dbContext = await dbContextFactory.CreateDbContextAsync(token);
            await dbContext.Database.MigrateAsync(token);
        }, cancellationToken);

        Log.Information("WorkshopManagement Database available");
    }
}
