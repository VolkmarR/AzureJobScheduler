using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Endpoints;
using AzureJobScheduler.Web.Observability;
using AzureJobScheduler.Web.Services;
using AzureJobScheduler.Web.Scheduling;
using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulerOpenTelemetry();

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddProblemDetails();
var configuredConnectionString = builder.Configuration.GetConnectionString("SchedulerDatabase")
    ?? throw new InvalidOperationException("Connection string 'SchedulerDatabase' is not configured.");
var connectionStringBuilder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(configuredConnectionString);
if (!Path.IsPathRooted(connectionStringBuilder.DataSource) &&
    !string.Equals(connectionStringBuilder.DataSource, ":memory:", StringComparison.OrdinalIgnoreCase))
{
    connectionStringBuilder.DataSource = Path.Combine(builder.Environment.ContentRootPath, connectionStringBuilder.DataSource);
}

var schedulerConnectionString = connectionStringBuilder.ToString();
builder.Services.AddDbContext<SchedulerDbContext>(options =>
    options.UseSqlite(schedulerConnectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IJobService, JobService>();
builder.Services.AddScoped<IJobSchedulingService, JobSchedulingService>();
builder.Services.AddScoped<JobTriggerHandler>();

var serviceBusOptions = builder.Configuration.GetSection("ServiceBus").Get<ServiceBusOptions>()
    ?? throw new InvalidOperationException("ServiceBus configuration is missing.");
builder.Services.AddSingleton(serviceBusOptions);
if (serviceBusOptions.Enabled)
{
    builder.Services.AddSingleton(_ => new ServiceBusClient(
        serviceBusOptions.ConnectionString,
        new ServiceBusClientOptions
        {
            RetryOptions =
            {
                MaxRetries = 1,
                TryTimeout = TimeSpan.FromSeconds(5)
            }
        }));
    builder.Services.AddSingleton(serviceProvider =>
        serviceProvider.GetRequiredService<ServiceBusClient>().CreateSender(serviceBusOptions.QueueName));
    builder.Services.AddSingleton<IJobMessageScheduler, AzureServiceBusJobMessageScheduler>();
    builder.Services.AddHostedService<JobProcessorHostedService>();
    builder.Services.AddHostedService<JobScheduleRecoveryService>();
}
else
{
    builder.Services.AddSingleton<IJobMessageScheduler, UnavailableJobMessageScheduler>();
}

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();
app.MapJobEndpoints();

var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(schedulerConnectionString).DataSource;
if (!string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase))
{
    var databaseDirectory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
    if (databaseDirectory is not null)
    {
        Directory.CreateDirectory(databaseDirectory);
    }
}

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
    await database.Database.MigrateAsync();
}

app.Run();

public partial class Program;
