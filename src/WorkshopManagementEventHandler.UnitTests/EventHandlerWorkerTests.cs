namespace Pitstop.WorkshopManagementEventHandler.UnitTests;

[TestClass]
public class EventHandlerWorkerTests
{
    private SqliteDbContextFactory _dbContextFactory;
    private EventHandlerWorker _sut;

    [TestInitialize]
    public void Initialize()
    {
        _dbContextFactory = new SqliteDbContextFactory();
        _sut = new EventHandlerWorker(new Mock<IMessageHandler>().Object, _dbContextFactory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _dbContextFactory.Dispose();
    }

    [TestMethod]
    public async Task Duplicate_VehicleRegistered_Followed_By_Valid_Vehicle_Should_Register_Valid_Vehicle()
    {
        // arrange
        var vehicle = new VehicleRegistered(Guid.NewGuid(), "AB-12-CD", "Volkswagen", "Golf", "customer-1");
        var otherVehicle = new VehicleRegistered(Guid.NewGuid(), "XY-98-ZZ", "Toyota", "Yaris", "customer-2");

        // act
        bool firstResult = await HandleAsync("VehicleRegistered", vehicle);
        bool duplicateResult = await HandleAsync("VehicleRegistered", vehicle); // redelivery: duplicate key
        bool otherResult = await HandleAsync("VehicleRegistered", otherVehicle);

        // assert
        Assert.IsTrue(firstResult);
        Assert.IsTrue(duplicateResult, "A duplicate is skipped and acknowledged.");
        Assert.IsTrue(otherResult, "A failed insert must not affect the next message.");
        await using var dbContext = _dbContextFactory.CreateDbContext();
        CollectionAssert.AreEquivalent(new[] { "AB-12-CD", "XY-98-ZZ" },
            await dbContext.Vehicles.Select(v => v.LicenseNumber).ToListAsync());
    }

    [TestMethod]
    public async Task Duplicate_CustomerRegistered_Should_Be_Skipped()
    {
        // arrange
        var customer = new CustomerRegistered(Guid.NewGuid(), "customer-1", "John Doe", "0612345678");

        // act
        bool firstResult = await HandleAsync("CustomerRegistered", customer);
        bool duplicateResult = await HandleAsync("CustomerRegistered", customer);

        // assert
        Assert.IsTrue(firstResult);
        Assert.IsTrue(duplicateResult);
        await using var dbContext = _dbContextFactory.CreateDbContext();
        Assert.AreEqual(1, await dbContext.Customers.CountAsync());
    }

    [TestMethod]
    public async Task MaintenanceJobPlanned_For_Unknown_Customer_And_Vehicle_Should_Register_All_Three()
    {
        // arrange
        var jobPlanned = CreateMaintenanceJobPlanned(Guid.NewGuid());

        // act
        bool result = await HandleAsync("MaintenanceJobPlanned", jobPlanned);

        // assert
        Assert.IsTrue(result);
        await using var dbContext = _dbContextFactory.CreateDbContext();
        var job = await dbContext.MaintenanceJobs
            .Include(j => j.Customer)
            .Include(j => j.Vehicle)
            .SingleAsync();
        Assert.AreEqual(jobPlanned.JobId, job.Id);
        Assert.AreEqual(jobPlanned.StartTime.Date, job.WorkshopPlanningDate);
        Assert.AreEqual("customer-1", job.Customer.CustomerId);
        Assert.AreEqual("AB-12-CD", job.Vehicle.LicenseNumber);
    }

    [TestMethod]
    public async Task Duplicate_MaintenanceJobPlanned_Should_Be_Skipped()
    {
        // arrange
        var jobPlanned = CreateMaintenanceJobPlanned(Guid.NewGuid());

        // act
        bool firstResult = await HandleAsync("MaintenanceJobPlanned", jobPlanned);
        bool duplicateResult = await HandleAsync("MaintenanceJobPlanned", jobPlanned);

        // assert
        Assert.IsTrue(firstResult);
        Assert.IsTrue(duplicateResult);
        await using var dbContext = _dbContextFactory.CreateDbContext();
        Assert.AreEqual(1, await dbContext.MaintenanceJobs.CountAsync());
    }

    [TestMethod]
    public async Task MaintenanceJobFinished_Should_Register_Actual_Times_And_Notes()
    {
        // arrange
        var jobPlanned = CreateMaintenanceJobPlanned(Guid.NewGuid());
        await HandleAsync("MaintenanceJobPlanned", jobPlanned);
        var jobFinished = new MaintenanceJobFinished(Guid.NewGuid(), jobPlanned.JobId,
            jobPlanned.StartTime.AddMinutes(15), jobPlanned.EndTime.AddMinutes(30), "Replaced brake pads");

        // act
        bool result = await HandleAsync("MaintenanceJobFinished", jobFinished);

        // assert
        Assert.IsTrue(result);
        await using var dbContext = _dbContextFactory.CreateDbContext();
        var job = await dbContext.MaintenanceJobs.SingleAsync();
        Assert.AreEqual(jobFinished.StartTime, job.ActualStartTime);
        Assert.AreEqual(jobFinished.EndTime, job.ActualEndTime);
        Assert.AreEqual("Replaced brake pads", job.Notes);
    }

    [TestMethod]
    public async Task MaintenanceJobFinished_For_Unknown_Job_Should_Return_False()
    {
        // arrange
        var jobFinished = new MaintenanceJobFinished(Guid.NewGuid(), Guid.NewGuid(),
            DateTime.Today.AddHours(8), DateTime.Today.AddHours(10), "Notes");

        // act
        bool result = await HandleAsync("MaintenanceJobFinished", jobFinished);

        // assert
        Assert.IsFalse(result, "The message must be dead-lettered.");
    }

    [TestMethod]
    public async Task Message_With_Invalid_Json_Should_Return_False()
    {
        // act
        bool result = await _sut.HandleMessageAsync("VehicleRegistered", "{ this is not json");

        // assert
        Assert.IsFalse(result);
    }

    private Task<bool> HandleAsync(string messageType, object message)
    {
        return _sut.HandleMessageAsync(messageType, JsonConvert.SerializeObject(message));
    }

    private static MaintenanceJobPlanned CreateMaintenanceJobPlanned(Guid jobId)
    {
        return new MaintenanceJobPlanned(Guid.NewGuid(), jobId,
            DateTime.Today.AddHours(8), DateTime.Today.AddHours(10),
            ("customer-1", "John Doe", "0612345678"),
            ("AB-12-CD", "Volkswagen", "Golf"),
            "Replace brake pads");
    }
}
