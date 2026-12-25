HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.UseRabbitMQMessageHandler(builder.Configuration);

builder.Services.AddSingleton(_ =>
{
    var connectionString = builder.Configuration.GetConnectionString("InvoiceServiceCN");
    return new PostgresInvoiceRepository(connectionString);
});
builder.Services.AddSingleton<IInvoiceRepository>(svc => svc.GetRequiredService<PostgresInvoiceRepository>());

// Singleton: the communicator only holds its settings and creates a new SmtpClient per send, so it is thread-safe.
builder.Services.AddSingleton<IEmailCommunicator>(_ =>
{
    var mailConfigSection = builder.Configuration.GetSection("Email");
    string mailHost = mailConfigSection["Host"];
    int mailPort = Convert.ToInt32(mailConfigSection["Port"]);
    string mailUserName = mailConfigSection["User"];
    string mailPassword = mailConfigSection["Pwd"];
    return new SMTPEmailCommunicator(mailHost, mailPort, mailUserName, mailPassword);
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<InvoiceWorker>();

builder.Services.AddSerilog((_, loggerConfiguration) =>
    loggerConfiguration.ReadFrom.Configuration(builder.Configuration));

IHost host = builder.Build();

// Create the database and tables once, before the worker starts handling messages.
await host.Services.GetRequiredService<PostgresInvoiceRepository>().InitializeDatabaseAsync();

await host.RunAsync();
