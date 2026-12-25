namespace Pitstop.WorkshopManagementAPI.Controllers;

/// <remarks>
/// Domain exceptions (invalid value, business rule violation, job not found, concurrency conflict) are not
/// caught here: <see cref="ErrorHandling.DomainExceptionHandler"/> turns them into ProblemDetails responses.
/// </remarks>
[Route("/api/[controller]")]
public class WorkshopPlanningController : ControllerBase
{
    private readonly IEventSourceRepository<WorkshopPlanning> _planningRepo;
    private readonly IPlanMaintenanceJobCommandHandler _planMaintenanceJobCommandHandler;
    private readonly IFinishMaintenanceJobCommandHandler _finishMaintenanceJobCommandHandler;

    public WorkshopPlanningController(
        IEventSourceRepository<WorkshopPlanning> planningRepo,
        IPlanMaintenanceJobCommandHandler planMaintenanceJobCommandHandler,
        IFinishMaintenanceJobCommandHandler finishMaintenanceJobCommand)
    {
        _planningRepo = planningRepo;
        _planMaintenanceJobCommandHandler = planMaintenanceJobCommandHandler;
        _finishMaintenanceJobCommandHandler = finishMaintenanceJobCommand;
    }

    [HttpGet]
    [Route("{planningDate}", Name = "GetByDate")]
    public async Task<IActionResult> GetByDate(DateTime planningDate)
    {
        var aggregateId = WorkshopPlanningId.Create(planningDate);
        var planning = await _planningRepo.GetByIdAsync(aggregateId);
        if (planning == null)
        {
            return NotFound();
        }

        return Ok(WorkshopPlanningDTO.CreateFrom(planning));
    }

    [HttpGet]
    [Route("{planningDate}/jobs/{jobId}")]
    public async Task<IActionResult> GetMaintenanceJobAsync(DateTime planningDate, Guid jobId)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblemResult();
        }

        var aggregateId = WorkshopPlanningId.Create(planningDate);
        var planning = await _planningRepo.GetByIdAsync(aggregateId);
        var job = planning?.Jobs?.FirstOrDefault(j => j.Id == jobId);
        if (job == null)
        {
            return NotFound();
        }
        return Ok(MaintenanceJobDTO.CreateFrom(job));
    }

    [HttpPost]
    [Route("{planningDate}/jobs")]
    public async Task<IActionResult> PlanMaintenanceJobAsync(DateTime planningDate, [FromBody] PlanMaintenanceJob command)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblemResult();
        }

        if (!AreWallClockTimes(nameof(command.StartTime), command.StartTime, nameof(command.EndTime), command.EndTime))
        {
            return ValidationProblemResult();
        }

        WorkshopPlanning planning = await _planMaintenanceJobCommandHandler.HandleCommandAsync(planningDate, command);

        // The route value must be the date string: the WorkshopPlanningId object itself isn't a valid route value.
        return CreatedAtRoute("GetByDate", new { planningDate = planning.Id.Value }, WorkshopPlanningDTO.CreateFrom(planning));
    }

    [HttpPut]
    [Route("{planningDate}/jobs/{jobId}/finish")]
    public async Task<IActionResult> FinishMaintenanceJobAsync(DateTime planningDate, Guid jobId, [FromBody] FinishMaintenanceJob command)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblemResult();
        }

        if (command.JobId != jobId)
        {
            ModelState.AddModelError(nameof(command.JobId),
                $"The job id in the body ({command.JobId}) doesn't match the job id in the URL ({jobId}).");
            return ValidationProblemResult();
        }

        if (!AreWallClockTimes(nameof(command.StartTime), command.StartTime, nameof(command.EndTime), command.EndTime))
        {
            return ValidationProblemResult();
        }

        WorkshopPlanning planning = await _finishMaintenanceJobCommandHandler.HandleCommandAsync(planningDate, command);
        if (planning == null)
        {
            return NotFound();
        }

        return Ok();
    }

    /// <summary>
    /// Job times are workshop wall-clock times: a date and a time without an offset or 'Z' (DateTime Kind
    /// Unspecified), as the WebApp sends them. A time with an offset or 'Z' is rejected (and a model error added),
    /// instead of guessing how it relates to the workshop's clock: the events would otherwise carry UTC or
    /// server-local times, which the consumers store as timestamp without time zone.
    /// </summary>
    private bool AreWallClockTimes(string startTimeName, DateTime startTime, string endTimeName, DateTime endTime)
    {
        bool valid = true;
        foreach ((string name, DateTime value) in new[] { (startTimeName, startTime), (endTimeName, endTime) })
        {
            if (value.Kind != DateTimeKind.Unspecified)
            {
                ModelState.AddModelError(name,
                    $"{name} must be a local workshop time without an offset or 'Z' (e.g. 2026-12-24T08:00:00).");
                valid = false;
            }
        }
        return valid;
    }

    /// <remarks>
    /// Built directly (instead of with ValidationProblem()) so it doesn't depend on a ProblemDetailsFactory
    /// from the request services, which keeps the controller unit-testable.
    /// </remarks>
    private BadRequestObjectResult ValidationProblemResult()
    {
        return BadRequest(new ValidationProblemDetails(ModelState) { Status = StatusCodes.Status400BadRequest });
    }
}
