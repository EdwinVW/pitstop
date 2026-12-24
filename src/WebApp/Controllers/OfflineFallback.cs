using Polly.Timeout;

namespace Pitstop.WebApp.Controllers;

/// <summary>
/// Shows the "offline" view of a module when one of its APIs can't be reached.
/// </summary>
/// <remarks>
/// Retrying happens in <see cref="TransientRetryHandler"/> (GET requests only). This class only decides what
/// the user sees once a call has failed for good. Errors that don't mean "API unavailable" (a bug, a 4xx that
/// the action doesn't handle) are not hidden behind the offline page: they go to the error page.
/// <para>
/// Refit wraps every exception thrown while sending a request (before a response is received) in an
/// <see cref="ApiRequestException"/>. That wrapper alone doesn't say whether the API is unavailable, so the
/// classification looks at the exception it wraps.
/// </para>
/// </remarks>
public static class OfflineFallback
{
    public static async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action, IActionResult offlineResult,
        Microsoft.Extensions.Logging.ILogger logger)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (IsApiUnavailable(ex))
        {
            logger.LogWarning(ex, "API unavailable; showing the offline page.");
            return offlineResult;
        }
    }

    internal static bool IsApiUnavailable(Exception exception)
    {
        return exception switch
        {
            ApiRequestException { InnerException: not null } requestException
                => IsApiUnavailable(requestException.InnerException),
            HttpRequestException => true,                                // connection refused, DNS, ...
            TimeoutRejectedException => true,                            // timeout of one attempt
            TaskCanceledException => true,                               // HttpClient timeout (all attempts)
            ApiException apiException => (int)apiException.StatusCode >= 500,
            _ => false
        };
    }
}
