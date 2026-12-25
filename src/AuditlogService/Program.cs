HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.UseRabbitMQMessageHandler(builder.Configuration);

builder.Services.AddSingleton(_ =>
    AuditlogWorkerConfig.CreateFrom(builder.Configuration.GetSection("Auditlog")["path"]));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<AuditLogWorker>();

builder.Services.AddSerilog((_, loggerConfiguration) =>
    loggerConfiguration.ReadFrom.Configuration(builder.Configuration));

IHost host = builder.Build();

await host.RunAsync();
