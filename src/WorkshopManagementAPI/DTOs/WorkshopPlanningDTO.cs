namespace Pitstop.WorkshopManagementAPI.DTOs;

public class WorkshopPlanningDTO
{
    public DateTime Date { get; set; }
    public List<MaintenanceJobDTO> Jobs { get; set; }

    public static WorkshopPlanningDTO CreateFrom(WorkshopPlanning planning)
    {
        return new WorkshopPlanningDTO
        {
            Date = (DateTime)planning.Id,
            Jobs = planning.Jobs.Select(MaintenanceJobDTO.CreateFrom).ToList()
        };
    }
}