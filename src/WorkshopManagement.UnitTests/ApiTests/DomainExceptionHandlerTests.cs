using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Pitstop.WorkshopManagementAPI.ErrorHandling;

namespace Pitstop.WorkshopManagement.UnitTests.ApiTests;

[TestClass]
public class DomainExceptionHandlerTests
{
    [TestMethod]
    public void InvalidValueException_Should_Map_To_400()
    {
        AssertMapping(new InvalidValueException("The specified license-number 'x' is not in the correct format."),
            StatusCodes.Status400BadRequest);
    }

    [TestMethod]
    public void MaintenanceJobNotFoundException_Should_Map_To_404()
    {
        AssertMapping(new MaintenanceJobNotFoundException("Maintenance job with id 1 not found."),
            StatusCodes.Status404NotFound);
    }

    [TestMethod]
    public void BusinessRuleViolationException_Should_Map_To_409()
    {
        AssertMapping(new BusinessRuleViolationException("An already finished job can not be finished."),
            StatusCodes.Status409Conflict);
    }

    [TestMethod]
    public void ConcurrencyException_Should_Map_To_409()
    {
        ProblemDetails problemDetails = DomainExceptionHandler.CreateProblemDetails(new ConcurrencyException());

        Assert.AreEqual(StatusCodes.Status409Conflict, problemDetails.Status);
        StringAssert.Contains(problemDetails.Detail, "changed by another request");
    }

    [TestMethod]
    public void Unknown_Exception_Should_Not_Be_Mapped()
    {
        Assert.IsNull(DomainExceptionHandler.CreateProblemDetails(new InvalidOperationException("Bug")));
    }

    [TestMethod]
    public async Task TryHandle_Should_Set_Status_Code_And_Write_ProblemDetails()
    {
        // arrange
        var problemDetailsServiceMock = new Mock<IProblemDetailsService>();
        problemDetailsServiceMock
            .Setup(s => s.TryWriteAsync(It.IsAny<ProblemDetailsContext>()))
            .ReturnsAsync(true);
        var sut = new DomainExceptionHandler(problemDetailsServiceMock.Object);
        var httpContext = new DefaultHttpContext();

        // act
        bool handled = await sut.TryHandleAsync(httpContext,
            new BusinessRuleViolationException("Rule violated."), CancellationToken.None);

        // assert
        Assert.IsTrue(handled);
        Assert.AreEqual(StatusCodes.Status409Conflict, httpContext.Response.StatusCode);
        problemDetailsServiceMock.Verify(s => s.TryWriteAsync(It.Is<ProblemDetailsContext>(c =>
            c.ProblemDetails.Detail == "Rule violated.")), Times.Once);
    }

    [TestMethod]
    public async Task TryHandle_With_Unknown_Exception_Should_Leave_It_To_The_Default_Handler()
    {
        // arrange
        var problemDetailsServiceMock = new Mock<IProblemDetailsService>();
        var sut = new DomainExceptionHandler(problemDetailsServiceMock.Object);

        // act
        bool handled = await sut.TryHandleAsync(new DefaultHttpContext(), new InvalidOperationException("Bug"),
            CancellationToken.None);

        // assert
        Assert.IsFalse(handled);
        problemDetailsServiceMock.VerifyNoOtherCalls();
    }

    private static void AssertMapping(Exception exception, int expectedStatus)
    {
        ProblemDetails problemDetails = DomainExceptionHandler.CreateProblemDetails(exception);

        Assert.AreEqual(expectedStatus, problemDetails.Status);
        Assert.AreEqual(exception.Message, problemDetails.Detail);
    }
}
