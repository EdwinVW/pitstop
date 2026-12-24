namespace Pitstop.WorkshopManagementAPI.CommandHandlers;

public class PlanMaintenanceJobCommandHandler : IPlanMaintenanceJobCommandHandler
{
    private readonly IOutboxSignal _outboxSignal;
    private readonly IEventSourceRepository<WorkshopPlanning> _planningRepo;

    public PlanMaintenanceJobCommandHandler(IOutboxSignal outboxSignal, IEventSourceRepository<WorkshopPlanning> planningRepo)
    {
        _outboxSignal = outboxSignal;
        _planningRepo = planningRepo;
    }

    public async Task<WorkshopPlanning> HandleCommandAsync(DateTime planningDate, PlanMaintenanceJob command)
    {
        // get or create workshop-planning
        var aggregateId = WorkshopPlanningId.Create(planningDate);
        var planning = await _planningRepo.GetByIdAsync(aggregateId);
        if (planning == null)
        {
            planning = WorkshopPlanning.Create(planningDate);
        }

        // handle command
        planning.PlanMaintenanceJob(command);

        // persist: the event store is the outbox, so the events are published by the outbox dispatcher
        IEnumerable<Event> events = planning.GetEvents();
        await _planningRepo.SaveAsync(
            planning.Id, planning.OriginalVersion, planning.Version, events);

        // wake up the dispatcher, so the events are published right away
        _outboxSignal.Notify();

        // return result
        return planning;
    }
}