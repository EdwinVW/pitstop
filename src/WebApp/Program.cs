var builder = WebApplication.CreateBuilder(args);

// setup logging
builder.Host.UseSerilog((context, logContext) =>
    logContext
        .ReadFrom.Configuration(builder.Configuration)
        .Enrich.WithMachineName()
);

// Add framework services
builder.Services.AddControllersWithViews(MvcOptionsSetup.Configure);

// Add health checks
builder.Services.AddHealthChecks();

// The clock, injected so "today" is testable.
builder.Services.AddSingleton(TimeProvider.System);

// Add the REST clients for the APIs
builder.Services.AddRestClients();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
}

// Gives a 404 (e.g. an unknown customer) a readable page instead of an empty response.
app.UseStatusCodePages();

app.UseStaticFiles();

app.UseHealthChecks("/hc");

app.MapDefaultControllerRoute();

app.Run();
