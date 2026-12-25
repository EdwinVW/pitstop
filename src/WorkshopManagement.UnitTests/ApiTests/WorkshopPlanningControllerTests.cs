using Microsoft.AspNetCore.Mvc;
using Pitstop.WorkshopManagementAPI.Controllers;

namespace Pitstop.WorkshopManagement.UnitTests.ApiTests;

[TestClass]
public class WorkshopPlanningControllerTests
{
    private Mock<IEventSourceRepository<WorkshopPlanning>> _repoMock;
    private Mock<IPlanMaintenanceJobCommandHandler> _planHandlerMock;
    private Mock<IFinishMaintenanceJobCommandHandler> _finishHandlerMock;
    private WorkshopPlanningController _sut;

    [TestInitialize]
    public void Initialize()
    {
        _repoMock = new Mock<IEventSourceRepository<WorkshopPlanning>>();
        _planHandlerMock = new Mock<IPlanMaintenanceJobCommandHandler>();
        _finishHandlerMock = new Mock<IFinishMaintenanceJobCommandHandler>();
        _sut = new WorkshopPlanningController(_repoMock.Object, _planHandlerMock.Object, _finishHandlerMock.Object);
    }

    [TestMethod]
    public async Task PlanMaintenanceJob_Should_Return_Created_With_Date_As_Route_Value()
    {
        // arrange
        DateTime date = DateTime.Today;
        PlanMaintenanceJob command = new PlanMaintenanceJobCommandBuilder().Build();
        WorkshopPlanning planning = WorkshopPlanning.Create(date);
        planning.PlanMaintenanceJob(command);
        _planHandlerMock.Setup(h => h.HandleCommandAsync(date, command)).ReturnsAsync(planning);

        // act
        IActionResult result = await _sut.PlanMaintenanceJobAsync(date, command);

        // assert
        var created = result as CreatedAtRouteResult;
        Assert.IsNotNull(created);
        Assert.AreEqual("GetByDate", created.RouteName);
        Assert.AreEqual(date.ToString("yyyy-MM-dd"), created.RouteValues["planningDate"]);
    }

    [TestMethod]
    public async Task FinishMaintenanceJob_With_Mismatching_JobId_Should_Return_400()
    {
        // arrange
        DateTime date = DateTime.Today;
        FinishMaintenanceJob command = new FinishMaintenanceJobCommandBuilder().WithJobId(Guid.NewGuid()).Build();

        // act
        IActionResult result = await _sut.FinishMaintenanceJobAsync(date, Guid.NewGuid(), command);

        // assert
        var badRequest = result as BadRequestObjectResult;
        Assert.IsNotNull(badRequest);
        var problem = badRequest.Value as ValidationProblemDetails;
        Assert.IsTrue(problem.Errors.ContainsKey(nameof(FinishMaintenanceJob.JobId)));
        _finishHandlerMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task FinishMaintenanceJob_For_Unknown_Planning_Should_Return_404()
    {
        // arrange
        DateTime date = DateTime.Today;
        Guid jobId = Guid.NewGuid();
        FinishMaintenanceJob command = new FinishMaintenanceJobCommandBuilder().WithJobId(jobId).Build();
        _finishHandlerMock.Setup(h => h.HandleCommandAsync(date, command)).ReturnsAsync((WorkshopPlanning)null);

        // act
        IActionResult result = await _sut.FinishMaintenanceJobAsync(date, jobId, command);

        // assert
        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task FinishMaintenanceJob_With_Matching_JobId_Should_Return_200()
    {
        // arrange
        DateTime date = DateTime.Today;
        Guid jobId = Guid.NewGuid();
        FinishMaintenanceJob command = new FinishMaintenanceJobCommandBuilder().WithJobId(jobId).Build();
        _finishHandlerMock.Setup(h => h.HandleCommandAsync(date, command)).ReturnsAsync(WorkshopPlanning.Create(date));

        // act
        IActionResult result = await _sut.FinishMaintenanceJobAsync(date, jobId, command);

        // assert
        Assert.IsInstanceOfType<OkResult>(result);
    }

    [TestMethod]
    public async Task GetMaintenanceJob_For_Unknown_Job_Should_Return_404()
    {
        // arrange
        DateTime date = DateTime.Today;
        _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<string>())).ReturnsAsync(WorkshopPlanning.Create(date));

        // act
        IActionResult result = await _sut.GetMaintenanceJobAsync(date, Guid.NewGuid());

        // assert
        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task PlanMaintenanceJob_With_Utc_Times_Should_Return_400()
    {
        // arrange
        DateTime date = DateTime.Today;
        DateTime startTime = DateTime.SpecifyKind(date.AddHours(8), DateTimeKind.Utc);
        var jobBuilder = new MaintenanceJobBuilder().WithStartTime(startTime).WithEndTime(startTime.AddHours(2));
        PlanMaintenanceJob command = new PlanMaintenanceJobCommandBuilder().WithMaintenanceJobBuilder(jobBuilder).Build();

        // act
        IActionResult result = await _sut.PlanMaintenanceJobAsync(date, command);

        // assert
        var badRequest = result as BadRequestObjectResult;
        Assert.IsNotNull(badRequest);
        var problem = badRequest.Value as ValidationProblemDetails;
        Assert.IsTrue(problem.Errors.ContainsKey(nameof(PlanMaintenanceJob.StartTime)));
        Assert.IsTrue(problem.Errors.ContainsKey(nameof(PlanMaintenanceJob.EndTime)));
        _planHandlerMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task FinishMaintenanceJob_With_Time_With_Offset_Should_Return_400()
    {
        // arrange
        // A time with an offset (e.g. +01:00) is deserialized as Kind Local.
        DateTime date = DateTime.Today;
        Guid jobId = Guid.NewGuid();
        DateTime startTime = DateTime.SpecifyKind(date.AddHours(8), DateTimeKind.Unspecified);
        DateTime endTime = DateTime.SpecifyKind(date.AddHours(10), DateTimeKind.Local);
        FinishMaintenanceJob command = new FinishMaintenanceJobCommandBuilder()
            .WithJobId(jobId)
            .WithActualStartTime(startTime)
            .WithActualEndTime(endTime)
            .Build();

        // act
        IActionResult result = await _sut.FinishMaintenanceJobAsync(date, jobId, command);

        // assert
        var badRequest = result as BadRequestObjectResult;
        Assert.IsNotNull(badRequest);
        var problem = badRequest.Value as ValidationProblemDetails;
        Assert.IsFalse(problem.Errors.ContainsKey(nameof(FinishMaintenanceJob.StartTime)));
        Assert.IsTrue(problem.Errors.ContainsKey(nameof(FinishMaintenanceJob.EndTime)));
        _finishHandlerMock.VerifyNoOtherCalls();
    }
}
