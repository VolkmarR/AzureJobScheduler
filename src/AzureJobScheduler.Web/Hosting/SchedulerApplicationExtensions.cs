using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Scheduling.AzureServiceBus;
using AzureJobScheduler.Web.Scheduling.TickerQ;
using AzureJobScheduler.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TickerQ.DependencyInjection;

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

        var provider = GetSchedulingProvider(builder.Configuration);
        builder.Services.AddOptions<JobSchedulingOptions>()
            .Bind(builder.Configuration.GetSection(JobSchedulingOptions.SectionName))
            .Validate(options => options.Provider == provider, "Scheduling provider configuration is invalid.")
            .ValidateOnStart();
        builder.Services.AddSingleton(SchedulingProviderInfo.From(provider));
        switch (provider)
        {
            case SchedulingProvider.AzureServiceBus:
                builder.Services.AddAzureServiceBusScheduling(builder.Configuration);
                break;
            case SchedulingProvider.TickerQ:
                builder.Services.AddTickerQScheduling();
                break;
            default:
                throw new InvalidOperationException($"Unsupported scheduling provider '{provider}'.");
        }

        builder.Services.AddHostedService<JobScheduleRecoveryService>();
        return builder;
    }

    public static WebApplication UseConfiguredJobScheduler(this WebApplication app)
    {
        var provider = app.Services.GetRequiredService<SchedulingProviderInfo>();
        if (provider.Provider == SchedulingProvider.TickerQ)
        {
            app.UseTickerQ();
        }

        return app;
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

    private static SchedulingProvider GetSchedulingProvider(IConfiguration configuration)
    {
        var section = configuration.GetSection(JobSchedulingOptions.SectionName);
        if (!section.Exists())
        {
            throw new InvalidOperationException(
                $"Configuration section '{JobSchedulingOptions.SectionName}' is missing.");
        }

        var configuredProvider = section[nameof(JobSchedulingOptions.Provider)];
        SchedulingProvider provider;
        if (string.Equals(configuredProvider, nameof(SchedulingProvider.AzureServiceBus), StringComparison.OrdinalIgnoreCase))
        {
            provider = SchedulingProvider.AzureServiceBus;
        }
        else if (string.Equals(configuredProvider, nameof(SchedulingProvider.TickerQ), StringComparison.OrdinalIgnoreCase))
        {
            provider = SchedulingProvider.TickerQ;
        }
        else
        {
            throw new InvalidOperationException(
                $"Scheduling:Provider must be either '{SchedulingProvider.AzureServiceBus}' or '{SchedulingProvider.TickerQ}'.");
        }

        return provider;
    }
}
