namespace Pitstop.CustomerManagementAPI.UnitTests;

[TestClass]
public class EfOutboxStoreTests
{
    private SqliteConnection _connection;
    private DbContextOptions<CustomerManagementDBContext> _options;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<CustomerManagementDBContext>().UseSqlite(_connection).Options;
        using var dbContext = new CustomerManagementDBContext(_options);
        dbContext.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _connection.Dispose();
    }

    [TestMethod]
    public async Task GetPending_Should_Return_The_Stored_Messages_In_Order()
    {
        // arrange
        await StoreAsync("first", "second", "third");
        using var dbContext = new CustomerManagementDBContext(_options);
        var sut = new EfOutboxStore(dbContext);

        // act
        IReadOnlyList<PendingOutboxMessage> pending = await sut.GetPendingAsync(2, CancellationToken.None);

        // assert
        Assert.HasCount(2, pending);
        Assert.AreEqual("CustomerRegistered", pending[0].MessageType);
        CollectionAssert.AreEqual(new[] { "first", "second" },
            pending.Select(p => (string)((JsonNode)p.Message)["CustomerId"]).ToArray());
    }

    [TestMethod]
    public async Task Published_Message_Should_Be_Published_As_Stored()
    {
        // arrange
        await StoreAsync("first");
        using var dbContext = new CustomerManagementDBContext(_options);
        var sut = new EfOutboxStore(dbContext);

        // act
        PendingOutboxMessage pending = (await sut.GetPendingAsync(10, CancellationToken.None)).Single();

        // assert: the publisher serializes the message again; that must give the stored JSON
        string stored = (await dbContext.OutboxMessages.SingleAsync()).Data;
        Assert.AreEqual(stored, MessageSerializer.Serialize(pending.Message));
    }

    [TestMethod]
    public async Task MarkPublished_Should_Delete_Only_That_Message()
    {
        // arrange
        await StoreAsync("first", "second");
        using var dbContext = new CustomerManagementDBContext(_options);
        var sut = new EfOutboxStore(dbContext);
        PendingOutboxMessage first = (await sut.GetPendingAsync(10, CancellationToken.None))[0];

        // act
        await sut.MarkPublishedAsync(first, CancellationToken.None);

        // assert
        IReadOnlyList<PendingOutboxMessage> pending = await sut.GetPendingAsync(10, CancellationToken.None);
        Assert.HasCount(1, pending);
        Assert.AreEqual("second", (string)((JsonNode)pending[0].Message)["CustomerId"]);
    }

    private async Task StoreAsync(params string[] ids)
    {
        using var dbContext = new CustomerManagementDBContext(_options);
        foreach (string id in ids)
        {
            dbContext.OutboxMessages.Add(OutboxMessage.CreateFrom(new Pitstop.CustomerManagementAPI.Events.CustomerRegistered(Guid.NewGuid(), id, "Name", "Street 1", "1234 AB", "City", "0612345678", "a@b.nl")));
        }
        await dbContext.SaveChangesAsync();
    }
}
