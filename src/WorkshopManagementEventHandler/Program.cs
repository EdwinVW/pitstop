IHost host = Host
    .CreateDefaultBuilder(args)
    .ConfigureServices((hostContext, services) =>
    {
        services.UseRabbitMQMessageHandler(hostContext.Configuration);

        // A factory (singleton) instead of a DbContext: the worker creates a short-lived context per message.
        var sqlConnectionString = hostContext.Configuration.GetConnectionString("WorkshopManagementCN");
        services.AddDbContextFactory<WorkshopManagementDBContext>(options => options.UseSqlServer(sqlConnectionString));

        services.AddHostedService<EventHandlerWorker>();
    })
    .UseSerilog((hostContext, loggerConfiguration) =>
    {
        loggerConfiguration.ReadFrom.Configuration(hostContext.Configuration);
    })
    .UseConsoleLifetime()
    .Build();

// Migrate the database once, before the worker starts handling messages.
await DBInitializer.InitializeAsync(host.Services.GetRequiredService<IDbContextFactory<WorkshopManagementDBContext>>());

await host.RunAsync();
