using System.Text.Json;
using System.Text.Json.Nodes;
using Pitstop.WorkshopManagementAPI.DTOs;

namespace Pitstop.WorkshopManagement.UnitTests.ApiTests;

[TestClass]
public class DtoMappingTests
{
    [TestMethod]
    public void MaintenanceJobDTO_Should_Take_The_Status_From_The_Domain()
    {
        // arrange
        MaintenanceJob plannedJob = new MaintenanceJobBuilder().Build();
        MaintenanceJob finishedJob = new MaintenanceJobBuilder().Build();
        finishedJob.Finish(finishedJob.PlannedTimeslot, "done");

        // act
        MaintenanceJobDTO planned = MaintenanceJobDTO.CreateFrom(plannedJob);
        MaintenanceJobDTO finished = MaintenanceJobDTO.CreateFrom(finishedJob);

        // assert
        Assert.AreEqual(MaintenanceJobStatus.Planned, planned.Status);
        Assert.IsNull(planned.ActualStartTime);
        Assert.AreEqual(MaintenanceJobStatus.Completed, finished.Status);
        Assert.AreEqual(finishedJob.PlannedTimeslot.StartTime, finished.ActualStartTime);
        Assert.AreEqual("done", finished.Notes);
    }

    [TestMethod]
    public void MaintenanceJobDTO_Should_Serialize_The_Status_As_Text()
    {
        // arrange
        MaintenanceJobDTO dto = MaintenanceJobDTO.CreateFrom(new MaintenanceJobBuilder().Build());

        // act
        JsonNode json = JsonSerializer.SerializeToNode(dto, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // assert: the wire format clients (the WebApp) rely on (serialized with the web defaults the API uses)
        Assert.AreEqual("Planned", (string)json["status"]);
    }

    [TestMethod]
    public void VehicleDTO_Should_Contain_The_OwnerId()
    {
        // arrange
        MaintenanceJobBuilder builder = new MaintenanceJobBuilder();
        MaintenanceJob job = builder.Build();

        // act
        VehicleDTO vehicle = VehicleDTO.CreateFrom(job.Vehicle);

        // assert
        Assert.AreEqual(builder.VehicleBuilder.LicenseNumber.Value, vehicle.LicenseNumber);
        Assert.AreEqual(builder.CustomerBuilder.Id, vehicle.OwnerId);
    }

    [TestMethod]
    public void WorkshopPlanningDTO_Should_Contain_The_Date_And_All_Jobs()
    {
        // arrange
        DateTime date = DateTime.Today;
        WorkshopPlanning planning = WorkshopPlanning.Create(date);
        PlanMaintenanceJob command = new PlanMaintenanceJobCommandBuilder().Build();
        planning.PlanMaintenanceJob(command);

        // act
        WorkshopPlanningDTO dto = WorkshopPlanningDTO.CreateFrom(planning);

        // assert
        Assert.AreEqual(date, dto.Date);
        Assert.AreEqual(1, dto.Jobs.Count);
        Assert.AreEqual(command.JobId, dto.Jobs[0].Id);
    }
}
