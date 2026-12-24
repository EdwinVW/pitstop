namespace Pitstop.WebApp.Models;

/// <summary>
/// Status of a maintenance job, as determined and returned by the WorkshopManagementAPI (sent as text).
/// </summary>
public enum MaintenanceJobStatus
{
    Planned,
    Completed
}
