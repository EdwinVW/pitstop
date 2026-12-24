namespace Pitstop.CustomerManagementAPI.Controllers;

[Route("/api/[controller]")]
public class CustomersController : ControllerBase
{
    // The Invoice and Notification services store these fields in nvarchar(50) columns. A longer value would
    // be accepted here but make the CustomerRegistered event fail (dead-letter) in those services.
    private const int MAX_FIELD_LENGTH = 50;

    private readonly IOutboxSignal _outboxSignal;
    private readonly CustomerManagementDBContext _dbContext;
    private readonly FeatureSettings _features;

    public CustomersController(CustomerManagementDBContext dbContext, IOutboxSignal outboxSignal,
        IOptions<FeatureSettings> features)
    {
        _dbContext = dbContext;
        _outboxSignal = outboxSignal;
        _features = features.Value;
    }

    [HttpGet]
    public async Task<IActionResult> GetAllAsync()
    {
        List<Customer> customers = await _dbContext.Customers.ToListAsync();
        return Ok(customers.Select(ToDTO).ToList());
    }

    [HttpGet]
    [Route("{customerId}", Name = "GetByCustomerId")]
    public async Task<IActionResult> GetByCustomerId(string customerId)
    {
        var customer = await _dbContext.Customers.FirstOrDefaultAsync(c => c.CustomerId == customerId);
        if (customer == null)
        {
            return NotFound();
        }
        return Ok(ToDTO(customer));
    }

    [HttpPost]
    public async Task<IActionResult> RegisterAsync([FromBody] RegisterCustomer command)
    {
        if (ModelState.IsValid)
        {
            Validate(command);
        }
        if (!ModelState.IsValid)
        {
            return BadRequest(new ValidationProblemDetails(ModelState) { Status = StatusCodes.Status400BadRequest });
        }

        // insert customer, with the CustomerRegistered event in the outbox (one transaction)
        Customer customer = Customer.CreateFrom(command);
        _dbContext.Customers.Add(customer);
        _dbContext.OutboxMessages.Add(OutboxMessage.CreateFrom(CustomerRegistered.CreateFrom(customer)));
        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Checking existence after the failed insert keeps this independent of provider-specific error codes.
            // Any other database error is rethrown and becomes a 500 ProblemDetails response.
            if (!await CustomerExistsAsync(command.CustomerId))
            {
                throw;
            }
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict",
                Detail = $"A customer with id {command.CustomerId} already exists."
            });
        }

        // wake up the outbox dispatcher, so the event is published right away
        _outboxSignal.Notify();

        // return result
        return CreatedAtRoute("GetByCustomerId", new { customerId = customer.CustomerId }, ToDTO(customer));
    }

    /// <summary>
    /// Validate the command (the command type has no validation attributes). Errors are added to the ModelState.
    /// </summary>
    private void Validate(RegisterCustomer command)
    {
        ValidateRequired(nameof(command.CustomerId), command.CustomerId);
        ValidateRequired(nameof(command.Name), command.Name);
        ValidateRequired(nameof(command.Address), command.Address);
        ValidateRequired(nameof(command.PostalCode), command.PostalCode);
        ValidateRequired(nameof(command.City), command.City);
        ValidateRequired(nameof(command.TelephoneNumber), command.TelephoneNumber);
        ValidateRequired(nameof(command.EmailAddress), command.EmailAddress);

        if (!string.IsNullOrWhiteSpace(command.EmailAddress) &&
            !System.Net.Mail.MailAddress.TryCreate(command.EmailAddress, out _))
        {
            ModelState.AddModelError(nameof(command.EmailAddress), "The email address is not valid.");
        }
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

    private CustomerDTO ToDTO(Customer customer) => CustomerDTO.CreateFrom(customer, _features.LoyaltyLevel);

    private Task<bool> CustomerExistsAsync(string customerId)
    {
        return _dbContext.Customers.AsNoTracking().AnyAsync(c => c.CustomerId == customerId);
    }
}
