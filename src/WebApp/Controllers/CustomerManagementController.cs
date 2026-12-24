namespace Pitstop.WebApp.Controllers;

public class CustomerManagementController : Controller
{
    private readonly ICustomerManagementAPI _customerManagementAPI;
    private readonly Microsoft.Extensions.Logging.ILogger _logger;

    public CustomerManagementController(ICustomerManagementAPI customerManagementAPI, ILogger<CustomerManagementController> logger)
    {
        _customerManagementAPI = customerManagementAPI;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            var model = new CustomerManagementViewModel
            {
                Customers = await _customerManagementAPI.GetCustomers()
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpGet]
    public async Task<IActionResult> Details(string id)
    {
        return await OfflineFallback.ExecuteAsync(async () =>
        {
            Customer customer = await _customerManagementAPI.GetCustomerById(id).NullIfNotFound();
            if (customer == null)
            {
                return NotFound();
            }

            var model = new CustomerManagementDetailsViewModel
            {
                Customer = customer
            };
            return View(model);
        }, Offline(), _logger);
    }

    [HttpGet]
    public IActionResult New()
    {
        var model = new CustomerManagementNewViewModel
        {
            Customer = new Customer()
        };
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Register([FromForm] CustomerManagementNewViewModel inputModel)
    {
        if (!ModelState.IsValid)
        {
            return View("New", inputModel);
        }

        return await OfflineFallback.ExecuteAsync(async () =>
        {
            // The command (with the new customer id) is created once; POST requests are never retried.
            RegisterCustomer cmd = RegisterCustomer.CreateFrom(inputModel);
            try
            {
                await _customerManagementAPI.RegisterCustomer(cmd);
            }
            catch (ApiException ex) when (ex.IsClientError())
            {
                inputModel.Error = await ex.GetProblemMessageAsync();
                return View("New", inputModel);
            }
            return RedirectToAction("Index");
        }, Offline(), _logger);
    }

    private ViewResult Offline() => View("Offline", new CustomerManagementOfflineViewModel());
}
