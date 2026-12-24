namespace Pitstop.WorkshopManagementAPI.CommandHandlers;

public class FinishMaintenanceJobCommandHandler : IFinishMaintenanceJobCommandHandler
{
    private readonly IOutboxSignal _outboxSignal;
    private readonly IEventSourceRepository<WorkshopPlanning> _planningRepo;

    public FinishMaintenanceJobCommandHandler(IOutboxSignal outboxSignal, IEventSourceRepository<WorkshopPlanning> planningRepo)
    {
        _outboxSignal = outboxSignal;
        _planningRepo = planningRepo;
    }

    public async Task<WorkshopPlanning> HandleCommandAsync(DateTime planningDate, FinishMaintenanceJob command)
    {
        // get planning
        var aggregateId = WorkshopPlanningId.Create(planningDate);
        var planning = await _planningRepo.GetByIdAsync(aggregateId);
        if (planning == null)
        {
            return null;
        }

        // handle command
        planning.FinishMaintenanceJob(command);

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