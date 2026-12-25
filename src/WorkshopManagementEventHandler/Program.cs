HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.UseRabbitMQMessageHandler(builder.Configuration);

// A factory (singleton) instead of a DbContext: the worker creates a short-lived context per message.
var connectionString = builder.Configuration.GetConnectionString("WorkshopManagementCN");
builder.Services.AddDbContextFactory<WorkshopManagementDBContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddHostedService<EventHandlerWorker>();

builder.Services.AddSerilog((_, loggerConfiguration) =>
    loggerConfiguration.ReadFrom.Configuration(builder.Configuration));

IHost host = builder.Build();

// Migrate the database once, before the worker starts handling messages.
await DBInitializer.InitializeAsync(host.Services.GetRequiredService<IDbContextFactory<WorkshopManagementDBContext>>());

await host.RunAsync();
