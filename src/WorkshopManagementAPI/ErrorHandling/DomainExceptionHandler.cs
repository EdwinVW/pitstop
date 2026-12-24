using Microsoft.AspNetCore.Diagnostics;

namespace Pitstop.WorkshopManagementAPI.ErrorHandling;

/// <summary>
/// Translates domain and repository exceptions into ProblemDetails responses with the matching status code.
/// </summary>
/// <remarks>
/// Exceptions that aren't mapped here are left to the default exception handler, which returns a 500
/// ProblemDetails response without exception details.
/// </remarks>
public sealed class DomainExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;

    public DomainExceptionHandler(IProblemDetailsService problemDetailsService)
    {
        _problemDetailsService = problemDetailsService;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        ProblemDetails problemDetails = CreateProblemDetails(exception);
        if (problemDetails == null)
        {
            return false;
        }

        Log.Warning("Request failed with {StatusCode}: {Detail}", problemDetails.Status, problemDetails.Detail);
        httpContext.Response.StatusCode = problemDetails.Status.Value;
        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }

    /// <summary>
    /// The ProblemDetails for a known exception, or null when the exception isn't mapped.
    /// </summary>
    internal static ProblemDetails CreateProblemDetails(Exception exception)
    {
        return exception switch
        {
            InvalidValueException => Create(StatusCodes.Status400BadRequest, "Invalid value", exception.Message),
            MaintenanceJobNotFoundException => Create(StatusCodes.Status404NotFound, "Not found", exception.Message),
            BusinessRuleViolationException => Create(StatusCodes.Status409Conflict, "Business rule violation",
                exception.Message),
            ConcurrencyException => Create(StatusCodes.Status409Conflict, "Concurrency conflict",
                "The planning was changed by another request. Reload the planning and try again."),
            _ => null
        };
    }

    private static ProblemDetails Create(int status, string title, string detail)
    {
        return new ProblemDetails { Status = status, Title = title, Detail = detail };
    }
}
