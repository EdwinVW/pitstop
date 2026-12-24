using Polly.Timeout;

namespace Pitstop.WebApp.UnitTests;

[TestClass]
public class OfflineFallbackTests
{
    [TestMethod]
    public async Task Unavailable_Api_Should_Show_The_Offline_Result()
    {
        // arrange
        var offline = new ViewResult { ViewName = "Offline" };
        int calls = 0;

        // act
        IActionResult result = await OfflineFallback.ExecuteAsync(() =>
        {
            calls++;
            throw new HttpRequestException("Connection refused");
        }, offline, NullLogger.Instance);

        // assert
        Assert.AreSame(offline, result);
        Assert.AreEqual(1, calls, "The fallback doesn't retry; retrying is done for GET requests by the handler.");
    }

    [TestMethod]
    public async Task Other_Errors_Should_Not_Be_Hidden_Behind_The_Offline_Page()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => OfflineFallback.ExecuteAsync(
            () => throw new InvalidOperationException("Bug"), new ViewResult(), NullLogger.Instance));
    }

    [TestMethod]
    public void IsApiUnavailable_Should_Classify_Exceptions()
    {
        Assert.IsTrue(OfflineFallback.IsApiUnavailable(new HttpRequestException()));
        Assert.IsTrue(OfflineFallback.IsApiUnavailable(new TimeoutRejectedException()));
        Assert.IsTrue(OfflineFallback.IsApiUnavailable(new TaskCanceledException()));
        Assert.IsFalse(OfflineFallback.IsApiUnavailable(new InvalidOperationException()));
        Assert.IsFalse(OfflineFallback.IsApiUnavailable(new NullReferenceException()));
    }

    [TestMethod]
    public async Task IsApiUnavailable_Should_Accept_5xx_But_Not_4xx()
    {
        Assert.IsTrue(OfflineFallback.IsApiUnavailable(await CatchApiException(HttpStatusCode.ServiceUnavailable)));
        Assert.IsFalse(OfflineFallback.IsApiUnavailable(await CatchApiException(HttpStatusCode.Conflict)));
        Assert.IsFalse(OfflineFallback.IsApiUnavailable(await CatchApiException(HttpStatusCode.BadRequest)));
    }

    [TestMethod]
    public void IsApiUnavailable_Should_Classify_A_Refit_Request_Exception_By_The_Exception_It_Wraps()
    {
        Assert.IsTrue(OfflineFallback.IsApiUnavailable(WrapInApiRequestException(new HttpRequestException())));
        Assert.IsTrue(OfflineFallback.IsApiUnavailable(WrapInApiRequestException(new TimeoutRejectedException())));
        Assert.IsTrue(OfflineFallback.IsApiUnavailable(WrapInApiRequestException(new TaskCanceledException())));
        Assert.IsFalse(OfflineFallback.IsApiUnavailable(WrapInApiRequestException(new InvalidOperationException())));
    }

    // The tests below use the real Refit clients behind the TransientRetryHandler (as registered in the WebApp),
    // with an API that refuses every connection. They cover every API the WebApp calls.

    [TestMethod]
    public async Task Unreachable_CustomerManagementAPI_Should_Show_The_Offline_Page()
    {
        var customerApi = CreateUnreachableClient<ICustomerManagementAPI>();
        var sut = new CustomerManagementController(customerApi, NullLogger<CustomerManagementController>.Instance);

        AssertOfflinePage<CustomerManagementOfflineViewModel>(await sut.Index());
        AssertOfflinePage<CustomerManagementOfflineViewModel>(await sut.Details("customer-1"));
    }

    [TestMethod]
    public async Task Unreachable_VehicleManagementAPI_Should_Show_The_Offline_Page()
    {
        var vehicleApi = CreateUnreachableClient<IVehicleManagementAPI>();
        var customerApi = CreateUnreachableClient<ICustomerManagementAPI>();
        var sut = new VehicleManagementController(vehicleApi, customerApi,
            NullLogger<VehicleManagementController>.Instance);

        AssertOfflinePage<VehicleManagementOfflineViewModel>(await sut.Index());
        AssertOfflinePage<VehicleManagementOfflineViewModel>(await sut.Details("AB-12-CD"));
        AssertOfflinePage<VehicleManagementOfflineViewModel>(await sut.New());
    }

    [TestMethod]
    public async Task Unreachable_WorkshopManagementAPI_Should_Show_The_Offline_Page()
    {
        var workshopApi = CreateUnreachableClient<IWorkshopManagementAPI>();
        var sut = new WorkshopManagementController(workshopApi, NullLogger<WorkshopManagementController>.Instance,
            TimeProvider.System);

        AssertOfflinePage<WorkshopManagementOfflineViewModel>(await sut.Index(null));
    }

    private static TClient CreateUnreachableClient<TClient>()
    {
        var api = new FakeApi(_ => throw new HttpRequestException("Connection refused"));
        var retryHandler = new TransientRetryHandler(TimeSpan.Zero) { InnerHandler = api };
        var httpClient = new HttpClient(retryHandler) { BaseAddress = new Uri("http://api/api") };
        var settings = new RefitSettings { ContentSerializer = new NewtonsoftJsonContentSerializer() };
        return RestService.ForGenerated<TClient>(httpClient, settings);
    }

    private static void AssertOfflinePage<TOfflineViewModel>(IActionResult result)
    {
        var view = result as ViewResult;
        Assert.AreEqual("Offline", view?.ViewName);
        Assert.IsInstanceOfType<TOfflineViewModel>(view.Model);
    }

    private static ApiRequestException WrapInApiRequestException(Exception exception)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "http://api/api/customers");
        return new ApiRequestException(request, HttpMethod.Get, new RefitSettings(), exception);
    }

    private static async Task<ApiException> CatchApiException(HttpStatusCode statusCode)
    {
        var client = new FakeApi(_ => new HttpResponseMessage(statusCode)).CreateClient<ICustomerManagementAPI>();
        return await Assert.ThrowsAsync<ApiException>(() => client.GetCustomers());
    }
}
