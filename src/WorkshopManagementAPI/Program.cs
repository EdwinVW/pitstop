var builder = WebApplication.CreateBuilder(args);

// setup logging
builder.Host.UseSerilog((context, logContext) => 
    logContext
        .ReadFrom.Configuration(builder.Configuration)
        .Enrich.WithMachineName()
);

// add repo
var eventStoreConnectionString = builder.Configuration.GetConnectionString("EventStoreCN");
builder.Services.AddSingleton(new PostgresWorkshopPlanningEventSourceRepository(eventStoreConnectionString, TimeProvider.System));
builder.Services.AddSingleton<IEventSourceRepository<WorkshopPlanning>>((sp) =>
    sp.GetRequiredService<PostgresWorkshopPlanningEventSourceRepository>());

var workshopManagementConnectionString = builder.Configuration.GetConnectionString("WorkshopManagementCN");
builder.Services.AddTransient<IVehicleRepository>((sp) => new PostgresRefDataRepository(workshopManagementConnectionString));
builder.Services.AddTransient<ICustomerRepository>((sp) => new PostgresRefDataRepository(workshopManagementConnectionString));

// add messagepublisher
builder.Services.UseRabbitMQMessagePublisher(builder.Configuration);

// Transactional outbox: the command handlers only store events; the outbox dispatcher publishes them.
// The event store is the outbox (unpublished events have Published = false).
builder.Services.AddOutbox(_ => new PostgresWorkshopPlanningOutboxStore(eventStoreConnectionString));

// add commandhandlers
builder.Services.AddCommandHandlers();

// Add framework services (endpoint routing; JSON with System.Text.Json and the ASP.NET Core web defaults:
// camelCase, read case-insensitively). The commands are classes with public readonly fields that are set
// through their constructor, so fields must be included.
builder.Services
    .AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.IncludeFields = true);

// The ProblemDetails responses (IProblemDetailsService) are written with the minimal-API JSON options,
// which are separate from the MVC options above; keep them the same.
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.IncludeFields = true);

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
    .AddNpgSql(eventStoreConnectionString, name: "EventStoreHC")
    .AddNpgSql(workshopManagementConnectionString, name: "WorkshopManagementStoreHC");

var app = builder.Build();

// Create the event store database and tables once, before requests are handled.
await app.Services.GetRequiredService<PostgresWorkshopPlanningEventSourceRepository>().InitializeDatabaseAsync();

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