using Pitstop.Infrastructure.Messaging.Outbox;

namespace Pitstop.Infrastructure.Messaging.UnitTests;

[TestClass]
public class OutboxDispatcherTests
{
    private FakeOutboxStore _store;
    private Mock<IMessagePublisher> _publisherMock;
    private List<string> _published;
    private OutboxSignal _signal;

    [TestInitialize]
    public void Initialize()
    {
        _store = new FakeOutboxStore();
        _published = new List<string>();
        _publisherMock = new Mock<IMessagePublisher>();
        _publisherMock
            .Setup(p => p.PublishMessageAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string>()))
            .Callback<string, object, string>((type, message, _) => _published.Add((string)message))
            .Returns(Task.CompletedTask);
        _signal = new OutboxSignal();
    }

    [TestMethod]
    public async Task Dispatch_Should_Publish_Pending_Messages_In_Order_And_Mark_Them()
    {
        // arrange
        _store.Add("m1", "m2", "m3");
        OutboxDispatcher sut = CreateDispatcher();

        // act
        int count = await sut.DispatchPendingAsync(CancellationToken.None);

        // assert
        Assert.AreEqual(3, count);
        CollectionAssert.AreEqual(new[] { "m1", "m2", "m3" }, _published);
        Assert.AreEqual(0, _store.PendingCount);
        _publisherMock.Verify(p => p.PublishMessageAsync("TestMessage", It.IsAny<object>(), ""), Times.Exactly(3));
    }

    [TestMethod]
    public async Task Dispatch_Should_Publish_More_Than_One_Batch()
    {
        // arrange
        _store.Add(Enumerable.Range(1, OutboxDispatcher.BATCH_SIZE + 1).Select(i => $"m{i}").ToArray());
        OutboxDispatcher sut = CreateDispatcher();

        // act
        int count = await sut.DispatchPendingAsync(CancellationToken.None);

        // assert
        Assert.AreEqual(OutboxDispatcher.BATCH_SIZE + 1, count);
        Assert.AreEqual(0, _store.PendingCount);
    }

    [TestMethod]
    public async Task Failed_Publish_Should_Stop_The_Cycle_And_Be_Retried_In_The_Next_One()
    {
        // arrange
        _store.Add("m1", "m2", "m3");
        _publisherMock
            .Setup(p => p.PublishMessageAsync(It.IsAny<string>(), "m2", It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("broker down"));
        OutboxDispatcher sut = CreateDispatcher();

        // act
        int firstCount = await sut.DispatchPendingAsync(CancellationToken.None);

        // assert: m3 is not published before m2
        Assert.AreEqual(1, firstCount);
        CollectionAssert.AreEqual(new[] { "m1" }, _published);
        Assert.AreEqual(2, _store.PendingCount);

        // act: the broker is back
        _publisherMock
            .Setup(p => p.PublishMessageAsync(It.IsAny<string>(), "m2", It.IsAny<string>()))
            .Callback<string, object, string>((type, message, _) => _published.Add((string)message))
            .Returns(Task.CompletedTask);
        int secondCount = await sut.DispatchPendingAsync(CancellationToken.None);

        // assert
        Assert.AreEqual(2, secondCount);
        CollectionAssert.AreEqual(new[] { "m1", "m2", "m3" }, _published);
    }

    [TestMethod]
    public async Task Failing_Store_Should_Not_Throw()
    {
        // arrange
        _store.FailOnRead = true;
        OutboxDispatcher sut = CreateDispatcher();

        // act
        int count = await sut.DispatchPendingAsync(CancellationToken.None);

        // assert
        Assert.AreEqual(0, count);
        _publisherMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Signal_Should_Start_A_Cycle_Without_Waiting_For_The_Polling_Interval()
    {
        // arrange: an interval that never passes during the test
        OutboxDispatcher sut = CreateDispatcher(pollingInterval: TimeSpan.FromHours(1));
        await sut.StartAsync(CancellationToken.None);
        try
        {
            // act
            _store.Add("m1");
            _signal.Notify();

            // assert
            await WaitUntilAsync(() => _published.Count == 1);
            CollectionAssert.AreEqual(new[] { "m1" }, _published);
        }
        finally
        {
            await sut.StopAsync(CancellationToken.None);
        }
    }

    [TestMethod]
    public async Task Start_Should_Publish_Messages_Left_From_A_Previous_Run()
    {
        // arrange
        _store.Add("m1");
        OutboxDispatcher sut = CreateDispatcher(pollingInterval: TimeSpan.FromHours(1));

        // act
        await sut.StartAsync(CancellationToken.None);
        try
        {
            // assert
            await WaitUntilAsync(() => _published.Count == 1);
        }
        finally
        {
            await sut.StopAsync(CancellationToken.None);
        }
    }

    [TestMethod]
    public void Signals_While_Busy_Should_Be_Combined_And_Never_Block()
    {
        // act & assert: Notify returns immediately, also when nobody reads the signal
        for (int i = 0; i < 1000; i++)
        {
            _signal.Notify();
        }
    }

    [TestMethod]
    public async Task AddOutbox_Should_Register_The_Signal_And_The_Dispatcher()
    {
        // arrange
        var services = new ServiceCollection();
        services.AddSingleton(_publisherMock.Object);
        services.AddOutbox(_ => _store);

        // act
        await using ServiceProvider provider = services.BuildServiceProvider();

        // assert
        Assert.AreSame(provider.GetRequiredService<OutboxSignal>(), provider.GetRequiredService<IOutboxSignal>());
        var hostedServices = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().ToList();
        Assert.HasCount(1, hostedServices);
        Assert.IsInstanceOfType<OutboxDispatcher>(hostedServices[0]);
    }

    private OutboxDispatcher CreateDispatcher(TimeSpan? pollingInterval = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<IOutboxStore>(_ => _store);
        ServiceProvider provider = services.BuildServiceProvider();
        return new OutboxDispatcher(provider.GetRequiredService<IServiceScopeFactory>(), _publisherMock.Object,
            _signal, pollingInterval ?? TimeSpan.FromHours(1), TimeProvider.System);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var timeout = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > timeout)
            {
                Assert.Fail("Condition not met within 5 seconds.");
            }
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Outbox store in memory. The message itself is a string, so the tests can check the published order.
    /// </summary>
    private class FakeOutboxStore : IOutboxStore
    {
        private readonly List<PendingOutboxMessage> _pending = new();
        private readonly object _lock = new();

        public bool FailOnRead { get; set; }

        public int PendingCount
        {
            get { lock (_lock) { return _pending.Count; } }
        }

        public void Add(params string[] messages)
        {
            lock (_lock)
            {
                _pending.AddRange(messages.Select(m => new PendingOutboxMessage(m, "TestMessage", m)));
            }
        }

        public Task<IReadOnlyList<PendingOutboxMessage>> GetPendingAsync(int maxCount, CancellationToken cancellationToken)
        {
            if (FailOnRead)
            {
                throw new InvalidOperationException("database down");
            }
            lock (_lock)
            {
                return Task.FromResult<IReadOnlyList<PendingOutboxMessage>>(_pending.Take(maxCount).ToList());
            }
        }

        public Task MarkPublishedAsync(PendingOutboxMessage message, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                _pending.Remove(message);
            }
            return Task.CompletedTask;
        }
    }
}
