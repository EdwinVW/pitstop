HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.UseRabbitMQMessageHandler(builder.Configuration);

builder.Services.AddSingleton(_ =>
{
    var connectionString = builder.Configuration.GetConnectionString("NotificationServiceCN");
    return new PostgresNotificationRepository(connectionString);
});
builder.Services.AddSingleton<INotificationRepository>(svc => svc.GetRequiredService<PostgresNotificationRepository>());

// Singleton: the notifier only holds its settings and creates a new SmtpClient per send, so it is thread-safe.
builder.Services.AddEmailOptions();
builder.Services.AddSingleton<IEmailNotifier>(serviceProvider =>
{
    EmailOptions email = serviceProvider.GetRequiredService<IOptions<EmailOptions>>().Value;
    return new SMTPEmailNotifier(email.Host, email.Port, email.User, email.Pwd);
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<NotificationWorker>();

builder.Services.AddSerilog((_, loggerConfiguration) =>
    loggerConfiguration.ReadFrom.Configuration(builder.Configuration));

IHost host = builder.Build();

// Create the database and tables once, before the worker starts handling messages.
await host.Services.GetRequiredService<PostgresNotificationRepository>().InitializeDatabaseAsync();

await host.RunAsync();
