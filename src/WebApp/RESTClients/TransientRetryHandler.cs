using Polly.Retry;
using Polly.Timeout;

namespace Pitstop.WebApp.RESTClients;

/// <summary>
/// Retries GET requests on transient failures: network errors, a timeout of one attempt, 408 and 5xx responses.
/// </summary>
/// <remarks>
/// Only GET requests are retried. A POST or PUT may already have been processed by the API when the response
/// is lost, so retrying it could register a customer, vehicle or job twice. 4xx responses are never retried:
/// they won't succeed on a second attempt.
/// </remarks>
public sealed class TransientRetryHandler : DelegatingHandler
{
    private const int MAX_RETRY_ATTEMPTS = 3;
    private static readonly TimeSpan DEFAULT_BASE_DELAY = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan ATTEMPT_TIMEOUT = TimeSpan.FromSeconds(10);

    private readonly ResiliencePipeline<HttpResponseMessage> _pipeline;

    public TransientRetryHandler() : this(DEFAULT_BASE_DELAY)
    {
    }

    /// <param name="baseDelay">Delay before the first retry; it doubles per retry. Tests pass a zero delay.</param>
    public TransientRetryHandler(TimeSpan baseDelay)
    {
        _pipeline = new ResiliencePipelineBuilder<HttpResponseMessage>()
            // Outer: retry with exponential backoff (with jitter, so clients don't retry in lockstep).
            .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
            {
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .Handle<TimeoutRejectedException>()
                    .HandleResult(response => IsTransient(response.StatusCode)),
                MaxRetryAttempts = MAX_RETRY_ATTEMPTS,
                Delay = baseDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                OnRetry = args =>
                {
                    Log.Warning(args.Outcome.Exception,
                        "Transient error calling an API ({StatusCode}). Retry {Attempt} of {MaxAttempts}.",
                        args.Outcome.Result?.StatusCode, args.AttemptNumber + 1, MAX_RETRY_ATTEMPTS);

                    // The failed response is replaced by the next attempt; release its connection.
                    args.Outcome.Result?.Dispose();
                    return default;
                }
            })
            // Inner: a timeout per attempt, so a hanging API doesn't use up the whole HttpClient timeout.
            .AddTimeout(ATTEMPT_TIMEOUT)
            .Build();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Method != HttpMethod.Get)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        return await _pipeline.ExecuteAsync(
            async token => await base.SendAsync(request, token), cancellationToken);
    }

    internal static bool IsTransient(HttpStatusCode statusCode)
    {
        return statusCode == HttpStatusCode.RequestTimeout || (int)statusCode >= 500;
    }
}
