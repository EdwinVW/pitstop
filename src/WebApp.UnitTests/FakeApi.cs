namespace Pitstop.WebApp.UnitTests;

/// <summary>
/// An HTTP message handler that answers requests with a configured function, so the real Refit clients can be
/// used without a running API. Every request is recorded.
/// </summary>
public class FakeApi : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

    public List<HttpRequestMessage> Requests { get; } = new();

    public FakeApi(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        _respond = respond;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        HttpResponseMessage response = _respond(request);

        // A real HttpClientHandler links the response to its request; Refit relies on that for its exceptions.
        response.RequestMessage = request;
        return Task.FromResult(response);
    }

    /// <summary>
    /// A Refit client (configured like the WebApp's) that sends its requests to this fake.
    /// </summary>
    public TClient CreateClient<TClient>()
    {
        var httpClient = new HttpClient(this) { BaseAddress = new Uri("http://api/api") };
        var settings = new RefitSettings { ContentSerializer = new NewtonsoftJsonContentSerializer() };
        return RestService.ForGenerated<TClient>(httpClient, settings);
    }

    public int CountRequests(HttpMethod method, string pathPart)
    {
        return Requests.Count(r => r.Method == method && r.RequestUri.AbsolutePath.Contains(pathPart));
    }

    public static HttpResponseMessage Json(HttpStatusCode statusCode, string json,
        string mediaType = "application/json")
    {
        return new HttpResponseMessage(statusCode) { Content = new StringContent(json, Encoding.UTF8, mediaType) };
    }

    public static HttpResponseMessage Problem(HttpStatusCode statusCode, string detail)
    {
        return Json(statusCode, $"{{\"title\":\"Business rule violation\",\"status\":{(int)statusCode},\"detail\":\"{detail}\"}}",
            "application/problem+json");
    }
}
