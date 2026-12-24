namespace Pitstop.VehicleManagementAPI.UnitTests;

[TestClass]
public class VehiclesControllerTests
{
    private SqliteConnection _connection;
    private DbContextOptions<VehicleManagementDBContext> _options;
    private Mock<IOutboxSignal> _outboxSignalMock;

    [TestInitialize]
    public void Initialize()
    {
        // An in-memory SQLite database lives as long as its connection is open.
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<VehicleManagementDBContext>().UseSqlite(_connection).Options;
        using var dbContext = new VehicleManagementDBContext(_options);
        dbContext.Database.EnsureCreated();

        _outboxSignalMock = new Mock<IOutboxSignal>();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _connection.Dispose();
    }

    [TestMethod]
    public async Task Register_Vehicle_Should_Store_It_With_The_Event_In_The_Outbox_With_Upper_Case_LicenseNumber()
    {
        // act
        IActionResult result = await RegisterAsync(CreateCommand("ab-12-cd"));

        // assert
        var created = result as CreatedAtRouteResult;
        Assert.IsNotNull(created);
        Assert.AreEqual("AB-12-CD", created.RouteValues["licenseNumber"]);
        using var dbContext = new VehicleManagementDBContext(_options);
        Assert.AreEqual("AB-12-CD", (await dbContext.Vehicles.SingleAsync()).LicenseNumber);
        OutboxMessage outboxMessage = await dbContext.OutboxMessages.SingleAsync();
        Assert.AreEqual("VehicleRegistered", outboxMessage.MessageType);
        Assert.AreEqual("AB-12-CD", (string)MessageSerializer.Deserialize(outboxMessage.Data)["LicenseNumber"]);
        _outboxSignalMock.Verify(s => s.Notify(), Times.Once);
    }

    [TestMethod]
    public async Task Register_Same_Vehicle_With_Other_Casing_Should_Return_409()
    {
        // arrange
        await RegisterAsync(CreateCommand("AB-12-CD"));

        // act
        IActionResult result = await RegisterAsync(CreateCommand("ab-12-cd"));

        // assert
        var conflict = result as ConflictObjectResult;
        Assert.IsNotNull(conflict);
        Assert.AreEqual(StatusCodes.Status409Conflict, ((ProblemDetails)conflict.Value).Status);
        Assert.AreEqual(1, await CountOutboxMessagesAsync());
        _outboxSignalMock.Verify(s => s.Notify(), Times.Once);
    }

    [TestMethod]
    public async Task Register_Vehicle_Without_LicenseNumber_Should_Return_400()
    {
        // act
        IActionResult result = await RegisterAsync(CreateCommand(null));

        // assert
        var problem = AssertValidationProblem(result);
        CollectionAssert.AreEquivalent(new[] { "LicenseNumber" }, problem.Errors.Keys.ToArray());
        _outboxSignalMock.VerifyNoOtherCalls();
        Assert.AreEqual(0, await CountOutboxMessagesAsync());
    }

    [TestMethod]
    public async Task Register_Vehicle_With_Invalid_LicenseNumber_Should_Return_400()
    {
        // act
        IActionResult result = await RegisterAsync(CreateCommand("123456"));

        // assert
        var problem = AssertValidationProblem(result);
        StringAssert.Contains(problem.Errors["LicenseNumber"][0], "not in the correct format");
    }

    [TestMethod]
    public async Task Register_Vehicle_Without_Owner_Should_Return_400()
    {
        // arrange
        var command = new RegisterVehicle(Guid.NewGuid(), "AB-12-CD", "Volkswagen", "Golf", ownerId: null);

        // act
        IActionResult result = await RegisterAsync(command);

        // assert
        var problem = AssertValidationProblem(result);
        CollectionAssert.AreEquivalent(new[] { "OwnerId" }, problem.Errors.Keys.ToArray());
    }

    [TestMethod]
    public async Task GetByLicenseNumber_Should_Ignore_Casing()
    {
        // arrange
        await RegisterAsync(CreateCommand("AB-12-CD"));
        using var dbContext = new VehicleManagementDBContext(_options);
        var sut = new VehiclesController(dbContext, _outboxSignalMock.Object);

        // act
        IActionResult result = await sut.GetByLicenseNumber("ab-12-cd");

        // assert
        Assert.IsInstanceOfType<OkObjectResult>(result);
    }

    private async Task<IActionResult> RegisterAsync(RegisterVehicle command)
    {
        using var dbContext = new VehicleManagementDBContext(_options);
        return await new VehiclesController(dbContext, _outboxSignalMock.Object).RegisterAsync(command);
    }

    private static RegisterVehicle CreateCommand(string licenseNumber)
    {
        return new RegisterVehicle(Guid.NewGuid(), licenseNumber, "Volkswagen", "Golf", "customer-1");
    }

    private static ValidationProblemDetails AssertValidationProblem(IActionResult result)
    {
        var badRequest = result as BadRequestObjectResult;
        Assert.IsNotNull(badRequest);
        var problem = badRequest.Value as ValidationProblemDetails;
        Assert.IsNotNull(problem);
        Assert.AreEqual(StatusCodes.Status400BadRequest, problem.Status);
        return problem;
    }

    private async Task<int> CountOutboxMessagesAsync()
    {
        using var dbContext = new VehicleManagementDBContext(_options);
        return await dbContext.OutboxMessages.CountAsync();
    }
}
