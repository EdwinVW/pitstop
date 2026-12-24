namespace Pitstop.WebApp.RESTClients;

public static class ApiCallExtensions
{
    /// <summary>
    /// Await a GET call and return null when the API answers 404 Not Found.
    /// </summary>
    /// <remarks>
    /// Refit throws an ApiException for every non-success status. A missing resource is an expected outcome
    /// for the WebApp (e.g. a vehicle the WorkshopManagement read model doesn't know yet), so it becomes null.
    /// </remarks>
    public static async Task<T> NullIfNotFound<T>(this Task<T> apiCall) where T : class
    {
        try
        {
            return await apiCall;
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>
    /// True when the API rejected the request (4xx): the user can correct it, retrying won't help.
    /// </summary>
    public static bool IsClientError(this ApiException exception)
    {
        int statusCode = (int)exception.StatusCode;
        return statusCode >= 400 && statusCode < 500;
    }

    /// <summary>
    /// A message for the user from the ProblemDetails in the error response: the detail, otherwise the
    /// validation errors, otherwise the title.
    /// </summary>
    public static async Task<string> GetProblemMessageAsync(this ApiException exception)
    {
        ApiProblemDetails problem = null;
        try
        {
            problem = await exception.GetContentAsAsync<ApiProblemDetails>();
        }
        catch (Exception)
        {
            // The body isn't (valid) JSON; fall back to the status code below.
        }

        if (!string.IsNullOrWhiteSpace(problem?.Detail))
        {
            return problem.Detail;
        }
        if (problem?.Errors?.Count > 0)
        {
            return string.Join(" ", problem.Errors.SelectMany(e => e.Value));
        }
        if (!string.IsNullOrWhiteSpace(problem?.Title))
        {
            return problem.Title;
        }
        return $"The request was rejected ({(int)exception.StatusCode} {exception.StatusCode}).";
    }
}
