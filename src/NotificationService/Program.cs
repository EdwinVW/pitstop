IHost host = Host
    .CreateDefaultBuilder(args)
    .ConfigureServices((hostContext, services) =>
    {
        services.UseRabbitMQMessageHandler(hostContext.Configuration);

        services.AddSingleton((svc) =>
        {
            var sqlConnectionString = hostContext.Configuration.GetConnectionString("NotificationServiceCN");
            return new SqlServerNotificationRepository(sqlConnectionString);
        });
        services.AddSingleton<INotificationRepository>(svc => svc.GetRequiredService<SqlServerNotificationRepository>());

        services.AddTransient<IEmailNotifier>((svc) =>
        {
            var mailConfigSection = hostContext.Configuration.GetSection("Email");
            string mailHost = mailConfigSection["Host"];
            int mailPort = Convert.ToInt32(mailConfigSection["Port"]);
            string mailUserName = mailConfigSection["User"];
            string mailPassword = mailConfigSection["Pwd"];
            return new SMTPEmailNotifier(mailHost, mailPort, mailUserName, mailPassword);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddHostedService<NotificationWorker>();
    })
    .UseSerilog((hostContext, loggerConfiguration) =>
    {
        loggerConfiguration.ReadFrom.Configuration(hostContext.Configuration);
    })
    .UseConsoleLifetime()
    .Build();

// Create or upgrade the database once, before the worker starts handling messages.
await host.Services.GetRequiredService<SqlServerNotificationRepository>().InitializeDatabaseAsync();

await host.RunAsync();