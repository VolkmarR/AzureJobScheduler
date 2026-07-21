using AzureJobScheduler.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Scheduling;

public sealed partial class JobScheduleRecoveryService(
    IServiceScopeFactory scopeFactory,
    ILogger<JobScheduleRecoveryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(isStartup: true, stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RecoverAsync(isStartup: false, stoppingToken);
        }
    }

    internal async Task RecoverAsync(bool isStartup, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
            var schedulingService = scope.ServiceProvider.GetRequiredService<IJobSchedulingService>();
            var triggerScheduler = scope.ServiceProvider.GetRequiredService<IJobTriggerScheduler>();
            var jobs = await dbContext.Jobs.AsNoTracking()
                .Where(job => !job.IsDeleted && (isStartup || job.ScheduledTriggerId == null))
                .Select(job => new { job.Id, job.ScheduledTriggerId })
                .ToListAsync(cancellationToken);

            foreach (var job in jobs)
            {
                var mustReplaceHandle = job.ScheduledTriggerId is not null &&
                    (triggerScheduler.RequiresStartupRescheduling ||
                     !triggerScheduler.OwnsTrigger(job.ScheduledTriggerId));
                if (job.ScheduledTriggerId is null || mustReplaceHandle)
                {
                    await schedulingService.ScheduleJobAsync(job.Id, mustReplaceHandle, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            LogRecoveryFailed(logger, exception);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Job schedule recovery pass failed; it will be retried.")]
    private static partial void LogRecoveryFailed(ILogger logger, Exception exception);
}
