namespace Pitstop.WorkshopManagement.UnitTests.CommandHandlerTests;

[TestClass]
public class PlanMaintenanceJobCommandHandlerTests
{
    [TestMethod]
    public async Task Given_An_Existing_Job_The_Handler_Should_Handle_The_Command()
    {
        // arrange
        DateTime date = DateTime.Today;
        string workshopPlanningId = date.ToString("yyyy-MM-dd");
        var initializingEvents = new Event[] {
                new WorkshopPlanningCreatedEventBuilder().WithDate(date).Build()
            };
        WorkshopPlanning planning = new WorkshopPlanning(date, initializingEvents);

        PlanMaintenanceJob command = new PlanMaintenanceJobCommandBuilder()
            .Build();

        Mock<IOutboxSignal> outboxSignalMock = new Mock<IOutboxSignal>();
        Mock<IEventSourceRepository<WorkshopPlanning>> repoMock =
            new Mock<IEventSourceRepository<WorkshopPlanning>>();

        repoMock
            .Setup(m => m.GetByIdAsync(It.Is<string>(p => p == workshopPlanningId)))
            .Returns(Task.FromResult(planning));

        repoMock
            .Setup(m => m.SaveAsync(
                It.Is<string>(p => p == planning.Id),
                It.Is<int>(p => p == 1),
                It.Is<int>(p => p == 2),
                It.IsAny<List<Event>>()
            ))
            .Returns(Task.CompletedTask);

        PlanMaintenanceJobCommandHandler sut =
            new PlanMaintenanceJobCommandHandler(outboxSignalMock.Object, repoMock.Object);

        // act
        WorkshopPlanning result = await sut.HandleCommandAsync(date, command);

        // assert
        outboxSignalMock.Verify(m => m.Notify(), Times.Once());
        repoMock.VerifyAll();
        repoMock.VerifyNoOtherCalls();
        Assert.IsInstanceOfType<WorkshopPlanning>(result);
    }

    [TestMethod]
    public async Task Given_A_Non_Existing_Planning_The_Handler_Should_Create_It()
    {
        // arrange
        DateTime date = DateTime.Today;
        string workshopPlanningId = date.ToString("yyyy-MM-dd");
        PlanMaintenanceJob command = new PlanMaintenanceJobCommandBuilder()
            .Build();

        Mock<IOutboxSignal> outboxSignalMock = new Mock<IOutboxSignal>();
        Mock<IEventSourceRepository<WorkshopPlanning>> repoMock =
            new Mock<IEventSourceRepository<WorkshopPlanning>>();

        repoMock
            .Setup(m => m.GetByIdAsync(It.Is<string>(p => p == workshopPlanningId)))
            .Returns(Task.FromResult<WorkshopPlanning>(null));

        repoMock
            .Setup(m => m.SaveAsync(
                It.Is<string>(p => p == workshopPlanningId),
                It.Is<int>(p => p == 0),
                It.Is<int>(p => p == 2),
                It.Is<IEnumerable<Event>>(p =>
                    p.First().MessageType == "WorkshopPlanningCreated" &&
                    p.Last().MessageType == "MaintenanceJobPlanned")
            ))
            .Returns(Task.CompletedTask);

        PlanMaintenanceJobCommandHandler sut =
            new PlanMaintenanceJobCommandHandler(outboxSignalMock.Object, repoMock.Object);

        // act
        WorkshopPlanning result = await sut.HandleCommandAsync(date, command);

        // assert
        outboxSignalMock.Verify(m => m.Notify(), Times.Once());
        repoMock.VerifyAll();
        repoMock.VerifyNoOtherCalls();
        Assert.IsInstanceOfType<WorkshopPlanning>(result);
    }

    [TestMethod]
    public async Task Failed_Save_Should_Not_Signal_The_Outbox()
    {
        // arrange
        DateTime date = DateTime.Today;
        PlanMaintenanceJob command = new PlanMaintenanceJobCommandBuilder().Build();

        Mock<IOutboxSignal> outboxSignalMock = new Mock<IOutboxSignal>();
        Mock<IEventSourceRepository<WorkshopPlanning>> repoMock =
            new Mock<IEventSourceRepository<WorkshopPlanning>>();
        repoMock
            .Setup(m => m.GetByIdAsync(It.IsAny<string>()))
            .Returns(Task.FromResult<WorkshopPlanning>(null));
        repoMock
            .Setup(m => m.SaveAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IEnumerable<Event>>()))
            .ThrowsAsync(new ConcurrencyException());

        PlanMaintenanceJobCommandHandler sut =
            new PlanMaintenanceJobCommandHandler(outboxSignalMock.Object, repoMock.Object);

        // act & assert
        await Assert.ThrowsExactlyAsync<ConcurrencyException>(() => sut.HandleCommandAsync(date, command));
        outboxSignalMock.Verify(m => m.Notify(), Times.Never());
    }
}
