namespace Pitstop.CustomerManagementAPI.UnitTests;

[TestClass]
public class CustomersControllerTests
{
    private SqliteConnection _connection;
    private DbContextOptions<CustomerManagementDBContext> _options;
    private Mock<IOutboxSignal> _outboxSignalMock;

    [TestInitialize]
    public void Initialize()
    {
        // An in-memory SQLite database lives as long as its connection is open.
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<CustomerManagementDBContext>().UseSqlite(_connection).Options;
        using var dbContext = new CustomerManagementDBContext(_options);
        dbContext.Database.EnsureCreated();

        _outboxSignalMock = new Mock<IOutboxSignal>();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _connection.Dispose();
    }

    [TestMethod]
    public async Task Register_Valid_Customer_Should_Store_It_With_The_Event_In_The_Outbox_And_Return_201()
    {
        // arrange
        RegisterCustomer command = CreateCommand("customer-1");

        // act
        IActionResult result = await RegisterAsync(command);

        // assert
        var created = result as CreatedAtRouteResult;
        Assert.IsNotNull(created);
        Assert.AreEqual("customer-1", created.RouteValues["customerId"]);
        using var dbContext = new CustomerManagementDBContext(_options);
        Assert.AreEqual(1, await dbContext.Customers.CountAsync());
        OutboxMessage outboxMessage = await dbContext.OutboxMessages.SingleAsync();
        Assert.AreEqual("CustomerRegistered", outboxMessage.MessageType);
        Assert.AreEqual("customer-1", (string)MessageSerializer.Deserialize(outboxMessage.Data)["CustomerId"]);
        _outboxSignalMock.Verify(s => s.Notify(), Times.Once);
    }

    [TestMethod]
    public async Task Register_Duplicate_Customer_Should_Return_409_And_Store_One_Event()
    {
        // arrange
        await RegisterAsync(CreateCommand("customer-1"));

        // act: a new controller and context, like a second request
        IActionResult result = await RegisterAsync(CreateCommand("customer-1"));

        // assert
        var conflict = result as ConflictObjectResult;
        Assert.IsNotNull(conflict);
        Assert.AreEqual(StatusCodes.Status409Conflict, ((ProblemDetails)conflict.Value).Status);
        Assert.AreEqual(1, await CountOutboxMessagesAsync());
        _outboxSignalMock.Verify(s => s.Notify(), Times.Once);
    }

    [TestMethod]
    public async Task Register_Customer_With_Missing_And_Invalid_Fields_Should_Return_400_With_All_Errors()
    {
        // arrange
        var command = new RegisterCustomer(Guid.NewGuid(), "customer-1", name: null, "Main street 1", "1234 AB",
            "Amsterdam", "0612345678", emailAddress: "not-an-email");

        // act
        IActionResult result = await RegisterAsync(command);

        // assert
        var problem = AssertValidationProblem(result);
        CollectionAssert.AreEquivalent(new[] { "Name", "EmailAddress" }, problem.Errors.Keys.ToArray());
        _outboxSignalMock.VerifyNoOtherCalls();
        Assert.AreEqual(0, await CountOutboxMessagesAsync());
    }

    [TestMethod]
    public async Task Register_Customer_With_Too_Long_Name_Should_Return_400()
    {
        // arrange
        var command = new RegisterCustomer(Guid.NewGuid(), "customer-1", new string('x', 51), "Main street 1",
            "1234 AB", "Amsterdam", "0612345678", "john@example.com");

        // act
        IActionResult result = await RegisterAsync(command);

        // assert
        var problem = AssertValidationProblem(result);
        StringAssert.Contains(problem.Errors["Name"][0], "50 characters");
    }

    [TestMethod]
    public async Task Register_Without_Body_Should_Return_400()
    {
        // arrange: the model binder reports a missing body as a ModelState error.
        var sut = CreateSut(new CustomerManagementDBContext(_options));
        sut.ModelState.AddModelError("command", "A non-empty request body is required.");

        // act
        IActionResult result = await sut.RegisterAsync(null);

        // assert
        AssertValidationProblem(result);
    }

    [TestMethod]
    public async Task Get_Customer_With_LoyaltyLevel_Feature_Off_Should_Not_Return_A_LoyaltyLevel()
    {
        // arrange
        await RegisterAsync(CreateCommand("customer-1"));
        using var dbContext = new CustomerManagementDBContext(_options);

        // act
        IActionResult result = await CreateSut(dbContext, loyaltyLevelEnabled: false).GetByCustomerId("customer-1");

        // assert
        var customer = (CustomerDTO)((OkObjectResult)result).Value;
        Assert.AreEqual("customer-1", customer.CustomerId);
        Assert.IsNull(customer.LoyaltyLevel);
        // the v1 JSON (serialized with the web defaults the API uses) has no loyaltyLevel property at all
        Assert.IsFalse(JsonSerializer.SerializeToNode(customer, new JsonSerializerOptions(JsonSerializerDefaults.Web)).AsObject().ContainsKey("loyaltyLevel"));
    }

    [TestMethod]
    public async Task Get_Customers_With_LoyaltyLevel_Feature_On_Should_Return_The_LoyaltyLevel_Per_City()
    {
        // arrange
        await RegisterAsync(CreateCommand("customer-1", "Amsterdam"));
        await RegisterAsync(CreateCommand("customer-2", "Den Haag"));
        await RegisterAsync(CreateCommand("customer-3", "Utrecht"));
        using var dbContext = new CustomerManagementDBContext(_options);

        // act
        IActionResult result = await CreateSut(dbContext, loyaltyLevelEnabled: true).GetAllAsync();

        // assert
        var customers = (List<CustomerDTO>)((OkObjectResult)result).Value;
        Assert.AreEqual(3, customers.Single(c => c.CustomerId == "customer-1").LoyaltyLevel);
        Assert.AreEqual(2, customers.Single(c => c.CustomerId == "customer-2").LoyaltyLevel);
        Assert.AreEqual(1, customers.Single(c => c.CustomerId == "customer-3").LoyaltyLevel);
    }

    private async Task<IActionResult> RegisterAsync(RegisterCustomer command)
    {
        using var dbContext = new CustomerManagementDBContext(_options);
        return await CreateSut(dbContext).RegisterAsync(command);
    }

    private CustomersController CreateSut(CustomerManagementDBContext dbContext, bool loyaltyLevelEnabled = false)
    {
        var features = Options.Create(new FeatureSettings { LoyaltyLevel = loyaltyLevelEnabled });
        return new CustomersController(dbContext, _outboxSignalMock.Object, features);
    }

    private static RegisterCustomer CreateCommand(string customerId, string city = "Amsterdam")
    {
        return new RegisterCustomer(Guid.NewGuid(), customerId, "John Doe", "Main street 1", "1234 AB", city,
            "0612345678", "john@example.com");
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
        using var dbContext = new CustomerManagementDBContext(_options);
        return await dbContext.OutboxMessages.CountAsync();
    }
}
