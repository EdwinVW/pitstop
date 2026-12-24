namespace Pitstop.WorkshopManagementAPI.Domain.BusinessRules;

public static class WorkshopPlanningRules
{
    /// <summary>
    /// The maximum number of parallel jobs in the workshop (restricted by the available workstations).
    /// </summary>
    private const int AVAILABLE_WORKSTATIONS = 3;

    public static void MaintenanceJobMustStartOnThePlanningDate(
        this WorkshopPlanning planning, PlanMaintenanceJob command)
    {
        // The planning of a day is one aggregate; a job of another day would end up in the wrong event stream.
        DateTime planningDate = planning.Id;
        if (command.StartTime.Date != planningDate)
        {
            throw new BusinessRuleViolationException(
                $"A maintenance job must start on the date of the planning ({planning.Id.Value}).");
        }
    }

    public static void MaintenanceJobIdMustBeUnique(
        this WorkshopPlanning planning, PlanMaintenanceJob command)
    {
        if (planning.Jobs.Any(j => j.Id == command.JobId))
        {
            throw new BusinessRuleViolationException(
                $"A maintenance job with id {command.JobId} already exists in this planning.");
        }
    }

    public static void NumberOfParallelMaintenanceJobsMustNotExceedAvailableWorkStations(
        this WorkshopPlanning planning, PlanMaintenanceJob command)
    {
        if (planning.Jobs.Count(j => j.PlannedTimeslot.OverlapsWith(command.StartTime, command.EndTime)) >= AVAILABLE_WORKSTATIONS)
        {
            throw new BusinessRuleViolationException(
                $"Maintenancejob overlaps with {AVAILABLE_WORKSTATIONS} or more other jobs. All {AVAILABLE_WORKSTATIONS} workstations are occupied.");
        }
    }

    public static void NumberOfParallelMaintenanceJobsOnAVehicleMustNotExceedOne(
        this WorkshopPlanning planning, PlanMaintenanceJob command)
    {
        // The command carries the license number as entered; normalize it via the value object
        // so the comparison with the (normalized) planned vehicles is case-insensitive.
        string licenseNumber = LicenseNumber.Create(command.VehicleInfo.LicenseNumber);
        if (planning.Jobs.Any(j => j.Vehicle.Id == licenseNumber &&
                j.PlannedTimeslot.OverlapsWith(command.StartTime, command.EndTime)))
        {
            throw new BusinessRuleViolationException($"Only 1 maintenance job can be executed on a vehicle during a certain time-slot.");
        }
    }
}