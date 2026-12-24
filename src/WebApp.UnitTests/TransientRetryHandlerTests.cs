namespace Pitstop.WebApp.UnitTests;

[TestClass]
public class TransientRetryHandlerTests
{
    [TestMethod]
    public async Task Get_With_Transient_Error_Should_Be_Retried_Until_It_Succeeds()
    {
        // arrange
        var responses = new Queue<HttpStatusCode>(new[] { HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK });
        var (client, api) = CreateClient(_ => new HttpResponseMessage(responses.Dequeue()));

        // act
        HttpResponseMessage response = await client.GetAsync("customers");

        // assert
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(2, api.Requests.Count);
    }

    [TestMethod]
    public async Task Get_With_Network_Error_Should_Be_Retried()
    {
        // arrange
        int calls = 0;
        var (client, api) = CreateClient(_ => ++calls == 1
            ? throw new HttpRequestException("Connection refused")
            : new HttpResponseMessage(HttpStatusCode.OK));

        // act
        HttpResponseMessage response = await client.GetAsync("customers");

        // assert
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task Get_That_Keeps_Failing_Should_Return_The_Last_Response_After_Three_Retries()
    {
        // arrange
        var (client, api) = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        // act
        HttpResponseMessage response = await client.GetAsync("customers");

        // assert
        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.AreEqual(4, api.Requests.Count);
    }

    [TestMethod]
    public async Task Get_With_Client_Error_Should_Not_Be_Retried()
    {
        // arrange
        var (client, api) = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        // act
        HttpResponseMessage response = await client.GetAsync("customers/unknown");

        // assert
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(1, api.Requests.Count);
    }

    [TestMethod]
    public async Task Post_Should_Never_Be_Retried()
    {
        // arrange
        var (client, api) = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        // act
        HttpResponseMessage response = await client.PostAsync("customers", new StringContent("{}"));

        // assert
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(1, api.Requests.Count);
    }

    [TestMethod]
    public void IsTransient_Should_Only_Accept_408_And_5xx()
    {
        Assert.IsTrue(TransientRetryHandler.IsTransient(HttpStatusCode.RequestTimeout));
        Assert.IsTrue(TransientRetryHandler.IsTransient(HttpStatusCode.InternalServerError));
        Assert.IsTrue(TransientRetryHandler.IsTransient(HttpStatusCode.GatewayTimeout));
        Assert.IsFalse(TransientRetryHandler.IsTransient(HttpStatusCode.BadRequest));
        Assert.IsFalse(TransientRetryHandler.IsTransient(HttpStatusCode.NotFound));
        Assert.IsFalse(TransientRetryHandler.IsTransient(HttpStatusCode.Conflict));
    }

    private static (HttpClient client, FakeApi api) CreateClient(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var api = new FakeApi(respond);
        var handler = new TransientRetryHandler(TimeSpan.Zero) { InnerHandler = api };
        return (new HttpClient(handler) { BaseAddress = new Uri("http://api/api/") }, api);
    }
}
