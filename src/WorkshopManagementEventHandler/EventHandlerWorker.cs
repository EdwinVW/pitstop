namespace Pitstop.WorkshopManagementEventHandler;

public class EventHandlerWorker : IHostedService, IMessageHandlerCallback
{
    private readonly IMessageHandler _messageHandler;
    private readonly IDbContextFactory<WorkshopManagementDBContext> _dbContextFactory;

    // The worker is a singleton (hosted service), so it can't hold a DbContext: a context that failed once
    // keeps the failed changes in its change tracker. Every message gets its own short-lived context instead.
    public EventHandlerWorker(IMessageHandler messageHandler,
        IDbContextFactory<WorkshopManagementDBContext> dbContextFactory)
    {
        _messageHandler = messageHandler;
        _dbContextFactory = dbContextFactory;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return _messageHandler.StartAsync(this, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return _messageHandler.StopAsync(cancellationToken);
    }

    public async Task<bool> HandleMessageAsync(string messageType, string message)
    {
        JsonNode messageNode = null;
        try
        {
            messageNode = MessageSerializer.Deserialize(message);
            switch (messageType)
            {
                case "CustomerRegistered":
                    await HandleAsync(MessageSerializer.Deserialize<CustomerRegistered>(messageNode));
                    break;
                case "VehicleRegistered":
                    await HandleAsync(MessageSerializer.Deserialize<VehicleRegistered>(messageNode));
                    break;
                case "MaintenanceJobPlanned":
                    await HandleAsync(MessageSerializer.Deserialize<MaintenanceJobPlanned>(messageNode));
                    break;
                case "MaintenanceJobFinished":
                    await HandleAsync(MessageSerializer.Deserialize<MaintenanceJobFinished>(messageNode));
                    break;
            }
        }
        catch (Exception ex)
        {
            string messageId = MessageSerializer.GetMessageId(messageNode) ?? "[unknown]";
            Log.Error(ex, "Error while handling {MessageType} message with id {MessageId}.", messageType, messageId);

            // Returning false makes the message-handler move the message to the dead-letter queue,
            // so it isn't lost and can be replayed once the cause has been fixed.
            return false;
        }

        // Message types this service isn't interested in are acknowledged too (the exchange is a fanout).
        return true;
    }

    private async Task HandleAsync(VehicleRegistered e)
    {
        Log.Information("Register Vehicle: {LicenseNumber}, {Brand}, {Type}, Owner Id: {OwnerId}",
            e.LicenseNumber, e.Brand, e.Type, e.OwnerId);

        await InsertIdempotentAsync(
            dbContext => dbContext.Vehicles.Add(new Vehicle
            {
                LicenseNumber = e.LicenseNumber,
                Brand = e.Brand,
                Type = e.Type,
                OwnerId = e.OwnerId
            }),
            dbContext => dbContext.Vehicles.AnyAsync(v => v.LicenseNumber == e.LicenseNumber),
            () => Log.Warning("Skipped adding vehicle with license number {LicenseNumber}: it already exists.",
                e.LicenseNumber));
    }

    private async Task HandleAsync(CustomerRegistered e)
    {
        Log.Information("Register Customer: {CustomerId}, {Name}, {TelephoneNumber}",
            e.CustomerId, e.Name, e.TelephoneNumber);

        await InsertIdempotentAsync(
            dbContext => dbContext.Customers.Add(new Customer
            {
                CustomerId = e.CustomerId,
                Name = e.Name,
                TelephoneNumber = e.TelephoneNumber
            }),
            dbContext => dbContext.Customers.AnyAsync(c => c.CustomerId == e.CustomerId),
            () => Log.Warning("Skipped adding customer with customer id {CustomerId}: it already exists.",
                e.CustomerId));
    }

    private async Task HandleAsync(MaintenanceJobPlanned e)
    {
        Log.Information("Register Maintenance Job: {JobId}, {StartTime}, {EndTime}, {CustomerName}, {LicenseNumber}",
            e.JobId, e.StartTime, e.EndTime, e.CustomerInfo.Name, e.VehicleInfo.LicenseNumber);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

        // A customer or vehicle that isn't known yet (its event hasn't been handled) is added along with the job.
        Customer customer = await dbContext.Customers.FirstOrDefaultAsync(c => c.CustomerId == e.CustomerInfo.Id)
            ?? new Customer
            {
                CustomerId = e.CustomerInfo.Id,
                Name = e.CustomerInfo.Name,
                TelephoneNumber = e.CustomerInfo.TelephoneNumber
            };

        Vehicle vehicle = await dbContext.Vehicles.FirstOrDefaultAsync(v => v.LicenseNumber == e.VehicleInfo.LicenseNumber)
            ?? new Vehicle
            {
                LicenseNumber = e.VehicleInfo.LicenseNumber,
                Brand = e.VehicleInfo.Brand,
                Type = e.VehicleInfo.Type,
                OwnerId = customer.CustomerId
            };

        await InsertIdempotentAsync(dbContext,
            ctx => ctx.MaintenanceJobs.Add(new MaintenanceJob
            {
                Id = e.JobId,
                StartTime = e.StartTime,
                EndTime = e.EndTime,
                Customer = customer,
                Vehicle = vehicle,
                WorkshopPlanningDate = e.StartTime.Date,
                Description = e.Description
            }),
            ctx => ctx.MaintenanceJobs.AnyAsync(j => j.Id == e.JobId),
            () => Log.Warning("Skipped adding maintenance job with id {JobId}: it already exists.", e.JobId));
    }

    private async Task HandleAsync(MaintenanceJobFinished e)
    {
        Log.Information("Finish Maintenance job: {JobId}, {ActualStartTime}, {EndTime}",
            e.JobId, e.StartTime, e.EndTime);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

        var job = await dbContext.MaintenanceJobs.FirstOrDefaultAsync(j => j.Id == e.JobId);
        if (job == null)
        {
            // Can't be handled now; the exception makes the message end up in the dead-letter queue.
            throw new InvalidOperationException($"Maintenance job with id {e.JobId} not found.");
        }

        job.ActualStartTime = e.StartTime;
        job.ActualEndTime = e.EndTime;
        job.Notes = e.Notes;
        await dbContext.SaveChangesAsync();
    }

    private async Task InsertIdempotentAsync(Action<WorkshopManagementDBContext> add,
        Func<WorkshopManagementDBContext, Task<bool>> exists, Action logSkipped)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        await InsertIdempotentAsync(dbContext, add, exists, logSkipped);
    }

    /// <summary>
    /// Insert an entity. When the insert fails because the entity already exists (a redelivered event),
    /// the event is skipped. Any other failure is rethrown, so the message is dead-lettered.
    /// </summary>
    /// <remarks>
    /// The existence check runs after a failed insert, in a fresh context, instead of interpreting
    /// provider-specific error codes. If the database itself is unavailable, that check fails too and the
    /// original problem surfaces.
    /// </remarks>
    private async Task InsertIdempotentAsync(WorkshopManagementDBContext dbContext,
        Action<WorkshopManagementDBContext> add, Func<WorkshopManagementDBContext, Task<bool>> exists,
        Action logSkipped)
    {
        try
        {
            add(dbContext);
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            await using var checkContext = await _dbContextFactory.CreateDbContextAsync();
            if (!await exists(checkContext))
            {
                throw;
            }
            logSkipped();
        }
    }
}
