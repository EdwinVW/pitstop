namespace Pitstop.WebApp.ViewModels;

public class WorkshopManagementViewModel
{
    public DateTime Date { get; set; }

    // "Today" according to the controller's TimeProvider, so the view doesn't read the clock itself.
    public DateTime Today { get; set; }
    public List<MaintenanceJob> MaintenanceJobs { get; set; }
}