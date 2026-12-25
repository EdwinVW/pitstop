namespace Pitstop.AuditlogService.UnitTests;

[TestClass]
public class AuditLogWorkerTests
{
    private string _logPath;

    [TestInitialize]
    public void Initialize()
    {
        _logPath = Path.Combine(Path.GetTempPath(), "pitstop-auditlog-tests", Guid.NewGuid().ToString("N"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_logPath))
        {
            Directory.Delete(_logPath, recursive: true);
        }
    }

    [TestMethod]
    public async Task HandleMessage_Should_Write_Full_Message_To_Audit_Log_File()
    {
        // arrange
        var sut = await CreateStartedSutAsync();
        string message = "{ \"MessageId\": \"3f1c\", \"Name\": \"John Doe\" }";

        // act
        bool result = await sut.HandleMessageAsync("CustomerRegistered", message);

        // assert
        Assert.IsTrue(result);
        string logFile = Directory.GetFiles(_logPath).Single();
        StringAssert.Contains(File.ReadAllText(logFile), message);
    }

    [TestMethod]
    public async Task HandleMessage_Should_Log_The_MessageType_From_The_Header()
    {
        // arrange: the header type differs from the type in the content, so the test shows which one is used.
        var sut = await CreateStartedSutAsync();
        string message = "{ \"MessageId\": \"3f1c\", \"MessageType\": \"SomethingElse\" }";

        // act
        await sut.HandleMessageAsync("CustomerRegistered", message);

        // assert
        StringAssert.Contains(File.ReadAllText(Directory.GetFiles(_logPath).Single()),
            $"MessageType: CustomerRegistered, Content: {message}");
    }

    [TestMethod]
    public async Task HandleMessage_Should_Use_A_File_Per_Day_And_Timestamp_From_The_TimeProvider()
    {
        // arrange
        var sut = await CreateStartedSutAsync(new FakeTimeProvider(new DateTime(2026, 12, 24, 6, 0, 0)));

        // act
        await sut.HandleMessageAsync("CustomerRegistered", "{}");

        // assert
        string logFile = Path.Combine(_logPath, "2026-12-24-auditlog.txt");
        Assert.IsTrue(File.Exists(logFile));
        StringAssert.StartsWith(File.ReadAllText(logFile), "2026-12-24 06:00:00:000000 - MessageType: CustomerRegistered, Content: {}");
    }

    [TestMethod]
    public async Task HandleMessage_With_Invalid_Json_Should_Still_Be_Audit_Logged()
    {
        // arrange
        var sut = await CreateStartedSutAsync();

        // act
        bool result = await sut.HandleMessageAsync("Unknown", "not json");

        // assert
        Assert.IsTrue(result);
        StringAssert.Contains(File.ReadAllText(Directory.GetFiles(_logPath).Single()), "MessageType: Unknown, Content: not json");
    }

    [TestMethod]
    public async Task HandleMessage_When_Log_File_Can_Not_Be_Written_Should_Throw()
    {
        // arrange: the log path is removed after StartAsync created it, so writing the file fails.
        var sut = await CreateStartedSutAsync();
        Directory.Delete(_logPath);

        // act & assert: the exception makes the message-handler dead-letter the message.
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => sut.HandleMessageAsync("CustomerRegistered", "{}"));
    }

    [TestMethod]
    public void Constructor_Should_Not_Create_The_Log_Folder()
    {
        // act
        CreateSut(new Mock<IMessageHandler>());

        // assert
        Assert.IsFalse(Directory.Exists(_logPath));
    }

    [TestMethod]
    public async Task StartAsync_Should_Create_The_Log_Folder_Before_Starting_The_Message_Handler()
    {
        // arrange: record whether the folder exists at the moment the message handler is started.
        bool folderExistedWhenHandlerStarted = false;
        var messageHandlerMock = new Mock<IMessageHandler>();
        messageHandlerMock
            .Setup(m => m.StartAsync(It.IsAny<IMessageHandlerCallback>(), It.IsAny<CancellationToken>()))
            .Callback(() => folderExistedWhenHandlerStarted = Directory.Exists(_logPath))
            .Returns(Task.CompletedTask);
        var sut = CreateSut(messageHandlerMock);

        // act
        await sut.StartAsync(CancellationToken.None);

        // assert
        Assert.IsTrue(folderExistedWhenHandlerStarted);
        messageHandlerMock.Verify(m => m.StartAsync(sut, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task StartAsync_When_Log_Folder_Exists_Should_Keep_Existing_Files()
    {
        // arrange
        Directory.CreateDirectory(_logPath);
        string existingFile = Path.Combine(_logPath, "2026-12-24-auditlog.txt");
        File.WriteAllText(existingFile, "existing entry");
        var sut = CreateSut(new Mock<IMessageHandler>());

        // act
        await sut.StartAsync(CancellationToken.None);

        // assert
        Assert.AreEqual("existing entry", File.ReadAllText(existingFile));
    }

    /// <summary>
    /// Creates the worker and starts it, like the host does, so the log folder exists.
    /// </summary>
    private async Task<AuditLogWorker> CreateStartedSutAsync(TimeProvider timeProvider = null)
    {
        var sut = CreateSut(new Mock<IMessageHandler>(), timeProvider);
        await sut.StartAsync(CancellationToken.None);
        return sut;
    }

    private AuditLogWorker CreateSut(Mock<IMessageHandler> messageHandlerMock, TimeProvider timeProvider = null)
    {
        return new AuditLogWorker(messageHandlerMock.Object, new AuditlogWorkerConfig { LogPath = _logPath },
            timeProvider ?? TimeProvider.System);
    }
}
