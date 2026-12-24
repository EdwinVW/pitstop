namespace Pitstop.WebApp.Controllers;

public class WorkshopManagementController : Controller
{
    private readonly IWorkshopManagementAPI _workshopManagementAPI;
    private readonly Microsoft.Extensions.Logging.ILogger _logger;
    private readonly TimeProvider _timeProvider;

    public WorkshopManagementController(IWorkshopManagementAPI workshopManagamentAPI,
        ILogger<WorkshopManagementController> logger, TimeProvider timeProvider)
    {
        _workshopManagementAPI = workshopManagamentAPI;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    public async Task<IActionResult> Index(DateTime? planningDate)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            DateTime today = _timeProvider.GetLocalNow().Date;
            DateTime date = planningDate ?? today;
            var model = new WorkshopManagementViewModel
            {
                Date = date,
                Today = today,
                MaintenanceJobs = new List<MaintenanceJob>()
            };

            // get planning (a day without jobs has no planning yet: 404)
            WorkshopPlanning planning = await _workshopManagementAPI.GetWorkshopPlanning(FormatDate(date)).NullIfNotFound();
            if (planning?.Jobs?.Count > 0)
            {
                model.MaintenanceJobs.AddRange(planning.Jobs.OrderBy(j => j.StartTime));
            }

            return View(model);
        }, Offline(), _logger);
    }

    [HttpGet]
    public async Task<IActionResult> Details(DateTime planningDate, string jobId)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            MaintenanceJob job = await _workshopManagementAPI.GetMaintenanceJob(FormatDate(planningDate), jobId).NullIfNotFound();
            if (job == null)
            {
                return NotFound();
            }

            var model = new WorkshopManagementDetailsViewModel
            {
                Date = planningDate,
                MaintenanceJob = job
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpGet]
    public async Task<IActionResult> New(DateTime planningDate)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            DateTime startTime = planningDate.Date.AddHours(8);

            var model = new WorkshopManagementNewViewModel
            {
                // The job id is generated once per form and posted back, so the same form can't create two jobs.
                Id = Guid.NewGuid(),
                Date = planningDate,
                StartTime = startTime,
                EndTime = startTime.AddHours(2),
                Vehicles = await GetAvailableVehiclesList()
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpGet]
    public async Task<IActionResult> Finish(DateTime planningDate, string jobId)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            MaintenanceJob job = await _workshopManagementAPI.GetMaintenanceJob(FormatDate(planningDate), jobId).NullIfNotFound();
            if (job == null)
            {
                return NotFound();
            }

            var model = new WorkshopManagementFinishViewModel
            {
                Id = job.Id,
                Date = planningDate,
                ActualStartTime = job.StartTime,
                ActualEndTime = job.EndTime
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpPost]
    public async Task<IActionResult> RegisterMaintenanceJob([FromForm] WorkshopManagementNewViewModel inputModel)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            if (!ModelState.IsValid)
            {
                return await NewViewAsync(inputModel, error: null);
            }

            string dateStr = FormatDate(inputModel.Date);
            DateTime startTime = inputModel.Date.Add(inputModel.StartTime.TimeOfDay);
            DateTime endTime = inputModel.Date.Add(inputModel.EndTime.TimeOfDay);

            // The WorkshopManagement read model is filled by events, so a just-registered vehicle or customer
            // can be missing for a moment.
            Vehicle vehicle = await _workshopManagementAPI.GetVehicleByLicenseNumber(inputModel.SelectedVehicleLicenseNumber).NullIfNotFound();
            if (vehicle == null)
            {
                return await NewViewAsync(inputModel,
                    $"Vehicle {inputModel.SelectedVehicleLicenseNumber} is not known yet. Try again in a moment.");
            }
            Customer customer = await _workshopManagementAPI.GetCustomerById(vehicle.OwnerId).NullIfNotFound();
            if (customer == null)
            {
                return await NewViewAsync(inputModel,
                    $"The owner of vehicle {vehicle.LicenseNumber} is not known yet. Try again in a moment.");
            }

            // The job id comes from the form (generated when the form was opened). Submitting the same form
            // twice is rejected by the API (the job id must be unique), so it can't plan the job twice.
            Guid jobId = inputModel.Id != Guid.Empty ? inputModel.Id : Guid.NewGuid();
            PlanMaintenanceJob planMaintenanceJobCommand = new PlanMaintenanceJob(Guid.NewGuid(), jobId, startTime, endTime,
                (customer.CustomerId, customer.Name, customer.TelephoneNumber),
                (vehicle.LicenseNumber, vehicle.Brand, vehicle.Type), inputModel.Description);
            try
            {
                await _workshopManagementAPI.PlanMaintenanceJob(dateStr, planMaintenanceJobCommand);
            }
            catch (ApiException ex) when (ex.IsClientError())
            {
                // 400 (invalid value), 404 or 409 (business rule): show the API's message in the form.
                return await NewViewAsync(inputModel, await ex.GetProblemMessageAsync());
            }

            return RedirectToAction("Index", new { planningDate = dateStr });
        }, Offline(), _logger);
    }

    [HttpPost]
    public async Task<IActionResult> FinishMaintenanceJob([FromForm] WorkshopManagementFinishViewModel inputModel)
    {
        if (!ModelState.IsValid)
        {
            return View("Finish", inputModel);
        }

        return await OfflineFallback.ExecuteAsync(async () =>
        {
            string dateStr = FormatDate(inputModel.Date);

            // ActualStartTime and ActualEndTime are [Required], so they have a value once the model is valid.
            DateTime actualStartTime = inputModel.Date.Add(inputModel.ActualStartTime.Value.TimeOfDay);
            DateTime actualEndTime = inputModel.Date.Add(inputModel.ActualEndTime.Value.TimeOfDay);

            FinishMaintenanceJob cmd = new FinishMaintenanceJob(Guid.NewGuid(), inputModel.Id,
                actualStartTime, actualEndTime, inputModel.Notes);
            try
            {
                await _workshopManagementAPI.FinishMaintenanceJob(dateStr, inputModel.Id.ToString("D"), cmd);
            }
            catch (ApiException ex) when (ex.IsClientError())
            {
                ModelState.AddModelError(string.Empty, await ex.GetProblemMessageAsync());
                return View("Finish", inputModel);
            }

            return RedirectToAction("Details", new { planningDate = dateStr, jobId = inputModel.Id });
        }, Offline(), _logger);
    }

    public IActionResult Error()
    {
        return View();
    }

    private async Task<IActionResult> NewViewAsync(WorkshopManagementNewViewModel inputModel, string error)
    {
        inputModel.Error = error;
        inputModel.Vehicles = await GetAvailableVehiclesList();
        return View("New", inputModel);
    }

    private async Task<IEnumerable<SelectListItem>> GetAvailableVehiclesList()
    {
        var vehicles = await _workshopManagementAPI.GetVehicles();
        return vehicles.Select(v =>
            new SelectListItem
            {
                Value = v.LicenseNumber,
                Text = $"{v.Brand} {v.Type} [{v.LicenseNumber}]"
            });
    }

    private static string FormatDate(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private ViewResult Offline() => View("Offline", new WorkshopManagementOfflineViewModel());
}
