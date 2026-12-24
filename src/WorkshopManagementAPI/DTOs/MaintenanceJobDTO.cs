namespace Pitstop.WorkshopManagementAPI.DTOs;

public class MaintenanceJobDTO
{
    public Guid Id { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public VehicleDTO Vehicle { get; set; }
    public CustomerDTO Customer { get; set; }
    public string Description { get; set; }
    public DateTime? ActualStartTime { get; set; }
    public DateTime? ActualEndTime { get; set; }
    public string Notes { get; set; }

    // Serialized as text ("Planned", "Completed"), so clients don't depend on the numeric values.
    [JsonConverter(typeof(JsonStringEnumConverter<MaintenanceJobStatus>))]
    public MaintenanceJobStatus Status { get; set; }

    public static MaintenanceJobDTO CreateFrom(MaintenanceJob job)
    {
        return new MaintenanceJobDTO
        {
            Id = job.Id,
            StartTime = job.PlannedTimeslot.StartTime,
            EndTime = job.PlannedTimeslot.EndTime,
            Vehicle = VehicleDTO.CreateFrom(job.Vehicle),
            Customer = CustomerDTO.CreateFrom(job.Customer),
            Description = job.Description,
            ActualStartTime = job.ActualTimeslot?.StartTime,
            ActualEndTime = job.ActualTimeslot?.EndTime,
            Notes = job.Notes,
            Status = job.Status
        };
    }
}