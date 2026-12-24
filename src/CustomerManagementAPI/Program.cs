var builder = WebApplication.CreateBuilder(args);

// setup logging
builder.Host.UseSerilog((context, logContext) => 
    logContext
        .ReadFrom.Configuration(builder.Configuration)
        .Enrich.WithMachineName()
);

// add DBContext
var sqlConnectionString = builder.Configuration.GetConnectionString("CustomerManagementCN");
builder.Services.AddDbContext<CustomerManagementDBContext>(options => options.UseSqlServer(sqlConnectionString));

// feature switches (see FeatureSettings)
builder.Services.Configure<FeatureSettings>(builder.Configuration.GetSection(FeatureSettings.SECTION_NAME));

// add messagepublisher
builder.Services.UseRabbitMQMessagePublisher(builder.Configuration);

// Transactional outbox: the controller stores the event with the data; the outbox dispatcher publishes it.
builder.Services.AddOutbox(sp => new EfOutboxStore(sp.GetRequiredService<CustomerManagementDBContext>()));

// Add framework services (endpoint routing; JSON with System.Text.Json and the ASP.NET Core web defaults:
// camelCase, read case-insensitively). The commands are classes with public readonly fields that are set
// through their constructor, so fields must be included.
builder.Services
    .AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.IncludeFields = true);

// The ProblemDetails responses (IProblemDetailsService) are written with the minimal-API JSON options,
// which are separate from the MVC options above; keep them the same.
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.IncludeFields = true);

// Unhandled errors are returned as ProblemDetails (500) without exception details.
builder.Services.AddProblemDetails();

// Register the Swagger generator, defining one or more Swagger documents
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "CustomerManagement API", Version = "v1" });
});

// Add health checks
builder.Services.AddHealthChecks()
    .AddDbContextCheck<CustomerManagementDBContext>();

var app = builder.Build();

// Migrate the database once, before requests are handled.
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<CustomerManagementDBContext>().MigrateDBAsync();
}

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

// Enable middleware to serve generated Swagger as a JSON endpoint.
app.UseSwagger();

// Enable middleware to serve swagger-ui (HTML, JS, CSS etc.), specifying the Swagger JSON endpoint.
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "CustomerManagement API - v1");
});

app.UseHealthChecks("/hc");

app.MapControllers();

app.Run();
