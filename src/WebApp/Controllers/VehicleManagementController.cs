namespace Pitstop.WebApp.Controllers;

public class VehicleManagementController : Controller
{
    private readonly IVehicleManagementAPI _vehicleManagementAPI;
    private readonly ICustomerManagementAPI _customerManagementAPI;
    private readonly Microsoft.Extensions.Logging.ILogger _logger;

    public VehicleManagementController(IVehicleManagementAPI vehicleManagementAPI,
        ICustomerManagementAPI customerManagementAPI, ILogger<VehicleManagementController> logger)
    {
        _vehicleManagementAPI = vehicleManagementAPI;
        _customerManagementAPI = customerManagementAPI;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            var model = new VehicleManagementViewModel
            {
                Vehicles = await _vehicleManagementAPI.GetVehicles()
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpGet]
    public async Task<IActionResult> Details(string licenseNumber)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            Vehicle vehicle = await _vehicleManagementAPI.GetVehicleByLicenseNumber(licenseNumber).NullIfNotFound();
            if (vehicle == null)
            {
                return NotFound();
            }

            Customer customer = await _customerManagementAPI.GetCustomerById(vehicle.OwnerId).NullIfNotFound();
            var model = new VehicleManagementDetailsViewModel
            {
                Vehicle = vehicle,
                // The owner id isn't checked by VehicleManagementAPI, so the customer can be unknown.
                Owner = customer?.Name ?? "(unknown owner)"
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpGet]
    public async Task<IActionResult> New()
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            var model = new VehicleManagementNewViewModel
            {
                Vehicle = new Vehicle(),
                Customers = await GetCustomersListAsync()
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpPost]
    public async Task<IActionResult> Register([FromForm] VehicleManagementNewViewModel inputModel)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            if (!ModelState.IsValid)
            {
                inputModel.Customers = await GetCustomersListAsync();
                return View("New", inputModel);
            }

            // The command is created once; POST requests are never retried.
            RegisterVehicle cmd = RegisterVehicle.CreateFrom(inputModel);
            try
            {
                await _vehicleManagementAPI.RegisterVehicle(cmd);
            }
            catch (ApiException ex) when (ex.IsClientError())
            {
                inputModel.Error = await ex.GetProblemMessageAsync();
                inputModel.Customers = await GetCustomersListAsync();
                return View("New", inputModel);
            }
            return RedirectToAction("Index");
        }, Offline(), _logger);
    }

    [HttpGet]
    public IActionResult Error()
    {
        return View();
    }

    private async Task<IEnumerable<SelectListItem>> GetCustomersListAsync()
    {
        var customers = await _customerManagementAPI.GetCustomers();
        return customers.Select(c => new SelectListItem { Value = c.CustomerId, Text = c.Name });
    }

    private ViewResult Offline() => View("Offline", new VehicleManagementOfflineViewModel());
}
