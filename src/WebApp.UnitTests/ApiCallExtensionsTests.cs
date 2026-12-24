namespace Pitstop.WebApp.UnitTests;

[TestClass]
public class ApiCallExtensionsTests
{
    [TestMethod]
    public async Task NullIfNotFound_Should_Return_Null_On_404()
    {
        var client = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.NotFound)).CreateClient<ICustomerManagementAPI>();

        Customer customer = await client.GetCustomerById("unknown").NullIfNotFound();

        Assert.IsNull(customer);
    }

    [TestMethod]
    public async Task NullIfNotFound_Should_Rethrow_Other_Errors()
    {
        var client = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)).CreateClient<ICustomerManagementAPI>();

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.GetCustomerById("1").NullIfNotFound());

        Assert.AreEqual(HttpStatusCode.InternalServerError, exception.StatusCode);
    }

    [TestMethod]
    public async Task GetProblemMessage_Should_Return_The_Detail()
    {
        ApiException exception = await RegisterCustomerAndCatch(
            FakeApi.Problem(HttpStatusCode.Conflict, "A customer with id 1 already exists."));

        Assert.IsTrue(exception.IsClientError());
        Assert.AreEqual("A customer with id 1 already exists.", await exception.GetProblemMessageAsync());
    }

    [TestMethod]
    public async Task GetProblemMessage_Should_Return_The_Validation_Errors()
    {
        ApiException exception = await RegisterCustomerAndCatch(FakeApi.Json(HttpStatusCode.BadRequest,
            "{\"title\":\"One or more validation errors occurred.\",\"status\":400," +
            "\"errors\":{\"Name\":[\"Name is required.\"],\"City\":[\"City is required.\"]}}",
            "application/problem+json"));

        Assert.AreEqual("Name is required. City is required.", await exception.GetProblemMessageAsync());
    }

    [TestMethod]
    public async Task GetProblemMessage_Without_Json_Body_Should_Return_The_Status()
    {
        ApiException exception = await RegisterCustomerAndCatch(
            new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("not json") });

        Assert.AreEqual("The request was rejected (400 BadRequest).", await exception.GetProblemMessageAsync());
    }

    [TestMethod]
    public async Task IsClientError_Should_Be_False_For_Server_Errors()
    {
        ApiException exception = await RegisterCustomerAndCatch(new HttpResponseMessage(HttpStatusCode.InternalServerError));

        Assert.IsFalse(exception.IsClientError());
    }

    private static async Task<ApiException> RegisterCustomerAndCatch(HttpResponseMessage response)
    {
        var client = new FakeApi(_ => response).CreateClient<ICustomerManagementAPI>();
        var command = new RegisterCustomer(Guid.NewGuid(), "1", "John", "Street 1", "1234 AB", "City", "06", "j@x.nl");
        return await Assert.ThrowsAsync<ApiException>(() => client.RegisterCustomer(command));
    }
}
