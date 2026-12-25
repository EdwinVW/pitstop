HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.UseRabbitMQMessageHandler(builder.Configuration);

builder.Services.AddSingleton(_ =>
{
    var connectionString = builder.Configuration.GetConnectionString("NotificationServiceCN");
    return new PostgresNotificationRepository(connectionString);
});
builder.Services.AddSingleton<INotificationRepository>(svc => svc.GetRequiredService<PostgresNotificationRepository>());

// Singleton: the notifier only holds its settings and creates a new SmtpClient per send, so it is thread-safe.
builder.Services.AddSingleton<IEmailNotifier>(_ =>
{
    var mailConfigSection = builder.Configuration.GetSection("Email");
    string mailHost = mailConfigSection["Host"];
    int mailPort = Convert.ToInt32(mailConfigSection["Port"]);
    string mailUserName = mailConfigSection["User"];
    string mailPassword = mailConfigSection["Pwd"];
    return new SMTPEmailNotifier(mailHost, mailPort, mailUserName, mailPassword);
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<NotificationWorker>();

builder.Services.AddSerilog((_, loggerConfiguration) =>
    loggerConfiguration.ReadFrom.Configuration(builder.Configuration));

IHost host = builder.Build();

// Create the database and tables once, before the worker starts handling messages.
await host.Services.GetRequiredService<PostgresNotificationRepository>().InitializeDatabaseAsync();

await host.RunAsync();
