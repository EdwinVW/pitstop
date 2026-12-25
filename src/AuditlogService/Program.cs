IHost host = Host
    .CreateDefaultBuilder(args)
    .ConfigureServices((hostContext, services) =>
    {
        services.UseRabbitMQMessageHandler(hostContext.Configuration);

        services.AddTransient<AuditlogWorkerConfig>((svc) =>
        {
            string configuredPath = hostContext.Configuration.GetSection("Auditlog")["path"];
            return AuditlogWorkerConfig.CreateFrom(configuredPath);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddHostedService<AuditLogWorker>();
    })
    .UseSerilog((hostContext, loggerConfiguration) =>
    {
        loggerConfiguration.ReadFrom.Configuration(hostContext.Configuration);
    })
    .UseConsoleLifetime()
    .Build();

await host.RunAsync();