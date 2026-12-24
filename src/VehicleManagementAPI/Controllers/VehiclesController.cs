namespace Pitstop.VehicleManagementAPI.Controllers;

[Route("/api/[controller]")]
public class VehiclesController : ControllerBase
{
    private const string NUMBER_PATTERN = @"^((\d{1,3}|[a-z]{1,3})-){2}(\d{1,3}|[a-z]{1,3})$";

    // Downstream services store these fields in (n)varchar(50) columns.
    private const int MAX_FIELD_LENGTH = 50;

    private readonly IOutboxSignal _outboxSignal;
    private readonly VehicleManagementDBContext _dbContext;

    public VehiclesController(VehicleManagementDBContext dbContext, IOutboxSignal outboxSignal)
    {
        _dbContext = dbContext;
        _outboxSignal = outboxSignal;
    }

    [HttpGet]
    public async Task<IActionResult> GetAllAsync()
    {
        return Ok(await _dbContext.Vehicles.ToListAsync());
    }

    [HttpGet]
    [Route("{licenseNumber}", Name = "GetByLicenseNumber")]
    public async Task<IActionResult> GetByLicenseNumber(string licenseNumber)
    {
        string normalizedLicenseNumber = NormalizeLicenseNumber(licenseNumber);
        var vehicle = await _dbContext.Vehicles.FirstOrDefaultAsync(v => v.LicenseNumber == normalizedLicenseNumber);
        if (vehicle == null)
        {
            return NotFound();
        }
        return Ok(vehicle);
    }

    /// <remarks>
    /// The owner must be specified, but isn't checked for existence: customers belong to CustomerManagementAPI,
    /// and checking would couple the services at runtime. The WebApp only offers existing customers.
    /// </remarks>
    [HttpPost]
    public async Task<IActionResult> RegisterAsync([FromBody] RegisterVehicle command)
    {
        if (ModelState.IsValid)
        {
            Validate(command);
        }
        if (!ModelState.IsValid)
        {
            return BadRequest(new ValidationProblemDetails(ModelState) { Status = StatusCodes.Status400BadRequest });
        }

        // insert vehicle (license numbers are stored in upper case, so 'ab-12-cd' and 'AB-12-CD' are one vehicle),
        // with the VehicleRegistered event in the outbox (one transaction)
        Vehicle vehicle = Vehicle.CreateFrom(command);
        vehicle.LicenseNumber = NormalizeLicenseNumber(vehicle.LicenseNumber);
        _dbContext.Vehicles.Add(vehicle);
        _dbContext.OutboxMessages.Add(OutboxMessage.CreateFrom(VehicleRegistered.CreateFrom(vehicle)));
        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Checking existence after the failed insert keeps this independent of provider-specific error codes.
            // Any other database error is rethrown and becomes a 500 ProblemDetails response.
            if (!await VehicleExistsAsync(vehicle.LicenseNumber))
            {
                throw;
            }
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict",
                Detail = $"A vehicle with license number {vehicle.LicenseNumber} already exists."
            });
        }

        // wake up the outbox dispatcher, so the event is published right away
        _outboxSignal.Notify();

        //return result
        return CreatedAtRoute("GetByLicenseNumber", new { licenseNumber = vehicle.LicenseNumber }, vehicle);
    }

    /// <summary>
    /// Validate the command (the command type has no validation attributes). Errors are added to the ModelState.
    /// </summary>
    private void Validate(RegisterVehicle command)
    {
        if (string.IsNullOrWhiteSpace(command.LicenseNumber))
        {
            ModelState.AddModelError(nameof(command.LicenseNumber), "LicenseNumber is required.");
        }
        else if (!Regex.IsMatch(command.LicenseNumber, NUMBER_PATTERN, RegexOptions.IgnoreCase))
        {
            ModelState.AddModelError(nameof(command.LicenseNumber),
                $"The specified license-number '{command.LicenseNumber}' was not in the correct format.");
        }

        ValidateRequired(nameof(command.Brand), command.Brand);
        ValidateRequired(nameof(command.Type), command.Type);
        ValidateRequired(nameof(command.OwnerId), command.OwnerId);
    }

    private void ValidateRequired(string field, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            ModelState.AddModelError(field, $"{field} is required.");
        }
        else if (value.Length > MAX_FIELD_LENGTH)
        {
            ModelState.AddModelError(field, $"{field} can't be longer than {MAX_FIELD_LENGTH} characters.");
        }
    }

    private Task<bool> VehicleExistsAsync(string licenseNumber)
    {
        return _dbContext.Vehicles.AsNoTracking().AnyAsync(v => v.LicenseNumber == licenseNumber);
    }

    private static string NormalizeLicenseNumber(string licenseNumber) => licenseNumber?.ToUpperInvariant();
}
