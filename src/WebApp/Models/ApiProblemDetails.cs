namespace Pitstop.WebApp.Models;

/// <summary>
/// The part of an API error response (ProblemDetails or ValidationProblemDetails) that the WebApp shows.
/// </summary>
public class ApiProblemDetails
{
    public string Title { get; set; }

    /// <summary>
    /// What went wrong, e.g. "Only 1 maintenance job can be executed on a vehicle during a certain time-slot."
    /// </summary>
    public string Detail { get; set; }

    /// <summary>
    /// Validation errors per field (only in a 400 ValidationProblemDetails).
    /// </summary>
    public Dictionary<string, string[]> Errors { get; set; }
}
