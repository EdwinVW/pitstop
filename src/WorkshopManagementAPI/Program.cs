var builder = WebApplication.CreateBuilder(args);

// setup logging
builder.Host.UseSerilog((context, logContext) => 
    logContext
        .ReadFrom.Configuration(builder.Configuration)
        .Enrich.WithMachineName()
);

// add repo
var eventStoreConnectionString = builder.Configuration.GetConnectionString("EventStoreCN");
builder.Services.AddSingleton(new SqlServerWorkshopPlanningEventSourceRepository(eventStoreConnectionString, TimeProvider.System));
builder.Services.AddSingleton<IEventSourceRepository<WorkshopPlanning>>((sp) =>
    sp.GetRequiredService<SqlServerWorkshopPlanningEventSourceRepository>());

var workshopManagementConnectionString = builder.Configuration.GetConnectionString("WorkshopManagementCN");
builder.Services.AddTransient<IVehicleRepository>((sp) => new SqlServerRefDataRepository(workshopManagementConnectionString));
builder.Services.AddTransient<ICustomerRepository>((sp) => new SqlServerRefDataRepository(workshopManagementConnectionString));

// add messagepublisher
builder.Services.UseRabbitMQMessagePublisher(builder.Configuration);

// Transactional outbox: the command handlers only store events; the outbox dispatcher publishes them.
// The event store is the outbox (unpublished events have Published = 0).
builder.Services.AddOutbox(_ => new SqlServerWorkshopPlanningOutboxStore(eventStoreConnectionString));

// add commandhandlers
builder.Services.AddCommandHandlers();

// Add framework services (endpoint routing; the commands and events are (de)serialized with Newtonsoft.Json).
builder.Services
    .AddControllers()
    .AddNewtonsoftJson();

// Errors are returned as ProblemDetails; domain exceptions get their own status code (400/404/409).
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// Register the Swagger generator, defining one or more Swagger documents
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo  { Title = "WorkshopManagement API", Version = "v1" });
});

// Add health checks
builder.Services.AddHealthChecks()
    .AddSqlServer(eventStoreConnectionString, name: "EventStoreHC")
    .AddSqlServer(workshopManagementConnectionString, name: "WorkshopManagementStoreHC");

var app = builder.Build();

// Create or upgrade the event store once, before requests are handled.
await app.Services.GetRequiredService<SqlServerWorkshopPlanningEventSourceRepository>().InitializeDatabaseAsync();

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

// Enable middleware to serve generated Swagger as a JSON endpoint.
app.UseSwagger();

// Enable middleware to serve swagger-ui (HTML, JS, CSS etc.), specifying the Swagger JSON endpoint.
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "WorkshopManagement API - v1");
});

app.UseHealthChecks("/hc");

app.MapControllers();

app.Run();