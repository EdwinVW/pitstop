namespace Pitstop.Infrastructure.Messaging;

/// <summary>
/// Shared retry pipeline for establishing a connection with RabbitMQ.
/// </summary>
/// <remarks>
/// This pipeline must always be executed with <c>ExecuteAsync</c> and an async callback that is awaited.
/// A synchronous policy around an async lambda only covers the code up to the first await: exceptions
/// thrown after that end up in a discarded Task and are never retried, logged or surfaced.
/// </remarks>
internal static class RabbitMQConnectionRetry
{
    private const int MAX_RETRY_ATTEMPTS = 9;
    private static readonly TimeSpan RETRY_DELAY = TimeSpan.FromSeconds(5);

    // A ResiliencePipeline is thread-safe and stateless between executions, so one instance can be shared.
    public static readonly ResiliencePipeline Pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            // The default ShouldHandle handles every exception except OperationCanceledException,
            // so cancellation (e.g. host shutdown during startup) stops retrying immediately.
            MaxRetryAttempts = MAX_RETRY_ATTEMPTS,
            Delay = RETRY_DELAY,
            BackoffType = DelayBackoffType.Constant,
            OnRetry = args =>
            {
                Log.Error(args.Outcome.Exception,
                    "Error connecting to RabbitMQ (attempt {Attempt} of {MaxAttempts}). Retrying in {Delay} sec.",
                    args.AttemptNumber + 1, MAX_RETRY_ATTEMPTS + 1, RETRY_DELAY.TotalSeconds);
                return default;
            }
        })
        .Build();
}
