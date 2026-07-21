using Azure.Messaging.ServiceBus;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Hosting;

public static class SchedulerApplicationExtensions
{
    public static WebApplicationBuilder AddSchedulerServices(this WebApplicationBuilder builder)
    {
        builder.Services.AddRazorPages();
        builder.Services.AddProblemDetails();
        builder.Services.AddDbContext<SchedulerDbContext>(options =>
            options.UseSqlite(GetSchedulerConnectionString(builder)));

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IJobService, JobService>();
        builder.Services.AddScoped<IJobSchedulingService, JobSchedulingService>();
        builder.Services.AddScoped<JobTriggerHandler>();

        AddServiceBus(builder);
        return builder;
    }

    public static async Task MigrateSchedulerDatabaseAsync(
        this WebApplication app,
        CancellationToken cancellationToken = default)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
        await database.Database.MigrateAsync(cancellationToken);
    }

    private static string GetSchedulerConnectionString(WebApplicationBuilder builder)
    {
        var configuredConnectionString = builder.Configuration.GetConnectionString("SchedulerDatabase")
            ?? throw new InvalidOperationException(
                "Connection string 'SchedulerDatabase' is not configured.");
        var connectionString = new SqliteConnectionStringBuilder(configuredConnectionString);

        if (IsFileDatabase(connectionString.DataSource))
        {
            connectionString.DataSource = Path.GetFullPath(
                connectionString.DataSource,
                builder.Environment.ContentRootPath);

            var databaseDirectory = Path.GetDirectoryName(connectionString.DataSource);
            if (databaseDirectory is not null)
            {
                Directory.CreateDirectory(databaseDirectory);
            }
        }

        return connectionString.ToString();
    }

    private static bool IsFileDatabase(string dataSource) =>
        !string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase);

    private static void AddServiceBus(WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("ServiceBus").Get<ServiceBusOptions>()
            ?? throw new InvalidOperationException("ServiceBus configuration is missing.");
        builder.Services.AddSingleton(options);

        if (!options.Enabled)
        {
            builder.Services.AddSingleton<IJobMessageScheduler, UnavailableJobMessageScheduler>();
            return;
        }

        builder.Services.AddSingleton(_ => new ServiceBusClient(
            options.ConnectionString,
            new ServiceBusClientOptions
            {
                RetryOptions =
                {
                    MaxRetries = 1,
                    TryTimeout = TimeSpan.FromSeconds(5)
                }
            }));
        builder.Services.AddSingleton(serviceProvider =>
            serviceProvider.GetRequiredService<ServiceBusClient>().CreateSender(options.QueueName));
        builder.Services.AddSingleton<IJobMessageScheduler, AzureServiceBusJobMessageScheduler>();
        builder.Services.AddHostedService<JobProcessorHostedService>();
        builder.Services.AddHostedService<JobScheduleRecoveryService>();
    }
}
