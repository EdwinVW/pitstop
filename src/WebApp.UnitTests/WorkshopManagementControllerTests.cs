namespace Pitstop.WebApp.UnitTests;

[TestClass]
public class WorkshopManagementControllerTests
{
    private const string VEHICLE_JSON =
        "{\"licenseNumber\":\"AB-12-CD\",\"brand\":\"Volkswagen\",\"type\":\"Golf\",\"ownerId\":\"customer-1\"}";
    private const string CUSTOMER_JSON =
        "{\"customerId\":\"customer-1\",\"name\":\"John Doe\",\"telephoneNumber\":\"0612345678\"}";

    [TestMethod]
    public async Task RegisterMaintenanceJob_Should_Plan_Once_With_The_JobId_From_The_Form()
    {
        // arrange
        string postedBody = null;
        var api = CreateApi(planResponse: request =>
        {
            postedBody = request.Content.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.Created);
        });
        WorkshopManagementNewViewModel inputModel = CreateInputModel();

        // act
        IActionResult result = await CreateSut(api).RegisterMaintenanceJob(inputModel);

        // assert
        Assert.IsInstanceOfType<RedirectToActionResult>(result);
        Assert.AreEqual(1, api.CountRequests(HttpMethod.Post, "/jobs"));
        StringAssert.Contains(postedBody, inputModel.Id.ToString());
    }

    [TestMethod]
    public async Task RegisterMaintenanceJob_Rejected_By_A_Business_Rule_Should_Show_The_Rule_In_The_Form()
    {
        // arrange
        var api = CreateApi(planResponse: _ => FakeApi.Problem(HttpStatusCode.Conflict,
            "Only 1 maintenance job can be executed on a vehicle during a certain time-slot."));

        // act
        IActionResult result = await CreateSut(api).RegisterMaintenanceJob(CreateInputModel());

        // assert
        var view = AssertView(result, "New");
        var model = (WorkshopManagementNewViewModel)view.Model;
        Assert.AreEqual("Only 1 maintenance job can be executed on a vehicle during a certain time-slot.", model.Error);
        Assert.IsNotNull(model.Vehicles, "The vehicle list must be filled again.");
        Assert.AreEqual(1, api.CountRequests(HttpMethod.Post, "/jobs"), "A rejected POST must not be retried.");
    }

    [TestMethod]
    public async Task RegisterMaintenanceJob_Rejected_With_Another_Client_Error_Should_Not_Look_Successful()
    {
        // arrange: before, every status other than 409 was swallowed and the user was redirected.
        var api = CreateApi(planResponse: _ => FakeApi.Problem(HttpStatusCode.BadRequest,
            "The specified start-time may not be after the specified end-time."));

        // act
        IActionResult result = await CreateSut(api).RegisterMaintenanceJob(CreateInputModel());

        // assert
        var view = AssertView(result, "New");
        Assert.AreEqual("The specified start-time may not be after the specified end-time.",
            ((WorkshopManagementNewViewModel)view.Model).Error);
    }

    [TestMethod]
    public async Task RegisterMaintenanceJob_With_Unavailable_Api_Should_Show_Offline_Without_Retrying_The_Post()
    {
        // arrange
        var api = CreateApi(planResponse: _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        // act
        IActionResult result = await CreateSut(api).RegisterMaintenanceJob(CreateInputModel());

        // assert
        AssertView(result, "Offline");
        Assert.AreEqual(1, api.CountRequests(HttpMethod.Post, "/jobs"));
    }

    [TestMethod]
    public async Task RegisterMaintenanceJob_For_A_Vehicle_The_ReadModel_Does_Not_Know_Yet_Should_Show_A_Message()
    {
        // arrange
        var api = new FakeApi(request => request.RequestUri.AbsolutePath switch
        {
            "/api/refdata/vehicles" => FakeApi.Json(HttpStatusCode.OK, $"[{VEHICLE_JSON}]"),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });

        // act
        IActionResult result = await CreateSut(api).RegisterMaintenanceJob(CreateInputModel());

        // assert
        var view = AssertView(result, "New");
        StringAssert.Contains(((WorkshopManagementNewViewModel)view.Model).Error, "is not known yet");
        Assert.AreEqual(0, api.CountRequests(HttpMethod.Post, "/jobs"));
    }

    [TestMethod]
    public async Task Details_Should_Show_The_Status_The_Api_Returns()
    {
        // arrange: the API sends the status as text; the WebApp doesn't calculate it itself
        string jobJson = "{\"id\":\"" + Guid.NewGuid() + "\",\"status\":\"Completed\",\"vehicle\":" + VEHICLE_JSON +
            ",\"customer\":" + CUSTOMER_JSON + "}";
        var api = new FakeApi(_ => FakeApi.Json(HttpStatusCode.OK, jobJson));

        // act
        IActionResult result = await CreateSut(api).Details(DateTime.Today, Guid.NewGuid().ToString());

        // assert
        var model = (WorkshopManagementDetailsViewModel)((ViewResult)result).Model;
        Assert.AreEqual(MaintenanceJobStatus.Completed, model.MaintenanceJob.Status);
    }

    [TestMethod]
    public async Task Index_Without_Date_Should_Show_Today_From_The_TimeProvider()
    {
        // arrange: no planning for the day yet (404)
        var api = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var timeProvider = new FakeTimeProvider(new DateTime(2026, 12, 24, 6, 0, 0));

        // act
        IActionResult result = await CreateSut(api, timeProvider).Index(planningDate: null);

        // assert
        var model = (WorkshopManagementViewModel)((ViewResult)result).Model;
        Assert.AreEqual(new DateTime(2026, 12, 24), model.Date);
        Assert.AreEqual(new DateTime(2026, 12, 24), model.Today);
        Assert.AreEqual(1, api.CountRequests(HttpMethod.Get, "/workshopplanning/2026-12-24"));
    }

    [TestMethod]
    public async Task Details_For_Unknown_Job_Should_Return_NotFound()
    {
        var api = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        IActionResult result = await CreateSut(api).Details(DateTime.Today, Guid.NewGuid().ToString());

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task Finish_For_Unknown_Job_Should_Return_NotFound()
    {
        var api = new FakeApi(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        IActionResult result = await CreateSut(api).Finish(DateTime.Today, Guid.NewGuid().ToString());

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public void FinishViewModel_Without_Actual_Times_Should_Be_Invalid()
    {
        // Before, the missing values led to an InvalidOperationException (.Value) and the offline page.
        var model = new WorkshopManagementFinishViewModel { Id = Guid.NewGuid(), Date = DateTime.Today };
        var results = new List<ValidationResult>();

        bool valid = Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        Assert.IsFalse(valid);
        CollectionAssert.AreEquivalent(new[] { "ActualStartTime", "ActualEndTime" },
            results.SelectMany(r => r.MemberNames).ToArray());
    }

    private static FakeApi CreateApi(Func<HttpRequestMessage, HttpResponseMessage> planResponse)
    {
        return new FakeApi(request => request.RequestUri.AbsolutePath switch
        {
            "/api/refdata/vehicles/AB-12-CD" => FakeApi.Json(HttpStatusCode.OK, VEHICLE_JSON),
            "/api/refdata/vehicles" => FakeApi.Json(HttpStatusCode.OK, $"[{VEHICLE_JSON}]"),
            "/api/refdata/customers/customer-1" => FakeApi.Json(HttpStatusCode.OK, CUSTOMER_JSON),
            var path when path.EndsWith("/jobs") && request.Method == HttpMethod.Post => planResponse(request),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });
    }

    private static WorkshopManagementController CreateSut(FakeApi api, TimeProvider timeProvider = null)
    {
        return new WorkshopManagementController(api.CreateClient<IWorkshopManagementAPI>(),
            NullLogger<WorkshopManagementController>.Instance, timeProvider ?? TimeProvider.System);
    }

    private static WorkshopManagementNewViewModel CreateInputModel()
    {
        return new WorkshopManagementNewViewModel
        {
            Id = Guid.NewGuid(),
            Date = DateTime.Today,
            StartTime = DateTime.Today.AddHours(8),
            EndTime = DateTime.Today.AddHours(10),
            Description = "Replace brake pads",
            SelectedVehicleLicenseNumber = "AB-12-CD"
        };
    }

    private static ViewResult AssertView(IActionResult result, string viewName)
    {
        var view = result as ViewResult;
        Assert.IsNotNull(view, $"Expected view '{viewName}', got {result?.GetType().Name}.");
        Assert.AreEqual(viewName, view.ViewName);
        return view;
    }
}
