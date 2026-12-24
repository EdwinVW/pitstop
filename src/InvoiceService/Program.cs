IHost host = Host
    .CreateDefaultBuilder(args)
    .ConfigureServices((hostContext, services) =>
    {
        services.UseRabbitMQMessageHandler(hostContext.Configuration);

        services.AddSingleton((svc) =>
        {
            var sqlConnectionString = hostContext.Configuration.GetConnectionString("InvoiceServiceCN");
            return new SqlServerInvoiceRepository(sqlConnectionString);
        });
        services.AddSingleton<IInvoiceRepository>(svc => svc.GetRequiredService<SqlServerInvoiceRepository>());

        services.AddTransient<IEmailCommunicator>((svc) =>
        {
            var mailConfigSection = hostContext.Configuration.GetSection("Email");
            string mailHost = mailConfigSection["Host"];
            int mailPort = Convert.ToInt32(mailConfigSection["Port"]);
            string mailUserName = mailConfigSection["User"];
            string mailPassword = mailConfigSection["Pwd"];
            return new SMTPEmailCommunicator(mailHost, mailPort, mailUserName, mailPassword);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddHostedService<InvoiceWorker>();
    })
    .UseSerilog((hostContext, loggerConfiguration) =>
    {
        loggerConfiguration.ReadFrom.Configuration(hostContext.Configuration);
    })
    .UseConsoleLifetime()
    .Build();

// Create or upgrade the database once, before the worker starts handling messages.
await host.Services.GetRequiredService<SqlServerInvoiceRepository>().InitializeDatabaseAsync();

await host.RunAsync();
