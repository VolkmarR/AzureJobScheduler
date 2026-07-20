using AzureJobScheduler.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Scheduling;

public sealed class JobScheduleRecoveryService(
    IServiceScopeFactory scopeFactory,
    ILogger<JobScheduleRecoveryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(force: true, stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RecoverAsync(force: false, stoppingToken);
        }
    }

    private async Task RecoverAsync(bool force, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
            var schedulingService = scope.ServiceProvider.GetRequiredService<IJobSchedulingService>();
            var jobIds = await dbContext.Jobs.AsNoTracking()
                .Where(job => !job.IsDeleted && (force || job.ScheduledMessageSequenceNumber == null))
                .Select(job => job.Id)
                .ToListAsync(cancellationToken);

            foreach (var jobId in jobIds)
            {
                await schedulingService.ScheduleJobAsync(jobId, force, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Job schedule recovery pass failed; it will be retried.");
        }
    }
}
