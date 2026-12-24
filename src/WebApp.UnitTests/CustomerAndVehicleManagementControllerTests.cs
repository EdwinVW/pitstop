namespace Pitstop.WebApp.UnitTests;

[TestClass]
public class CustomerAndVehicleManagementControllerTests
{
    [TestMethod]
    public async Task Register_Customer_Rejected_By_The_Api_Should_Show_The_Reason_And_Post_Once()
    {
        // arrange
        var api = new FakeApi(_ => FakeApi.Problem(HttpStatusCode.Conflict, "A customer with id 1 already exists."));
        var sut = new CustomerManagementController(api.CreateClient<ICustomerManagementAPI>(),
            NullLogger<CustomerManagementController>.Instance);
        var inputModel = new CustomerManagementNewViewModel
        {
            Customer = new Customer
            {
                Name = "John Doe", Address = "Main street 1", PostalCode = "1234 AB", City = "Amsterdam",
                TelephoneNumber = "0612345678", EmailAddress = "john@example.com"
            }
        };

        // act
        IActionResult result = await sut.Register(inputModel);

        // assert
        var view = result as ViewResult;
        Assert.AreEqual("New", view?.ViewName);
        Assert.AreEqual("A customer with id 1 already exists.", ((CustomerManagementNewViewModel)view.Model).Error);
        Assert.AreEqual(1, api.CountRequests(HttpMethod.Post, "/customers"));
    }

    [TestMethod]
    public async Task Vehicle_Details_For_Unknown_Vehicle_Should_Return_NotFound()
    {
        var vehicleApi = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var customerApi = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var sut = CreateVehicleController(vehicleApi, customerApi);

        IActionResult result = await sut.Details("XX-99-XX");

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task Vehicle_Details_With_Unknown_Owner_Should_Show_The_Vehicle()
    {
        // arrange
        var vehicleApi = new FakeApi(_ => FakeApi.Json(HttpStatusCode.OK,
            "{\"licenseNumber\":\"AB-12-CD\",\"brand\":\"Volkswagen\",\"type\":\"Golf\",\"ownerId\":\"unknown\"}"));
        var customerApi = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var sut = CreateVehicleController(vehicleApi, customerApi);

        // act
        IActionResult result = await sut.Details("AB-12-CD");

        // assert
        var model = (VehicleManagementDetailsViewModel)((ViewResult)result).Model;
        Assert.AreEqual("AB-12-CD", model.Vehicle.LicenseNumber);
        Assert.AreEqual("(unknown owner)", model.Owner);
    }

    [TestMethod]
    public async Task Register_Vehicle_With_Invalid_Input_Should_Fill_The_Customer_List_Again()
    {
        // arrange: before, the owner dropdown was empty after a validation error.
        var vehicleApi = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.Created));
        var customerApi = new FakeApi(_ => FakeApi.Json(HttpStatusCode.OK,
            "[{\"customerId\":\"customer-1\",\"name\":\"John Doe\"}]"));
        var sut = CreateVehicleController(vehicleApi, customerApi);
        sut.ModelState.AddModelError("SelectedCustomerId", "Owner is required");

        // act
        IActionResult result = await sut.Register(new VehicleManagementNewViewModel { Vehicle = new Vehicle() });

        // assert
        var model = (VehicleManagementNewViewModel)((ViewResult)result).Model;
        Assert.AreEqual("John Doe", model.Customers.Single().Text);
        Assert.AreEqual(0, vehicleApi.Requests.Count);
    }

    private static VehicleManagementController CreateVehicleController(FakeApi vehicleApi, FakeApi customerApi)
    {
        return new VehicleManagementController(vehicleApi.CreateClient<IVehicleManagementAPI>(),
            customerApi.CreateClient<ICustomerManagementAPI>(), NullLogger<VehicleManagementController>.Instance);
    }
}
