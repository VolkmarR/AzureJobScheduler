using AzureJobScheduler.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Scheduling;

public sealed partial class JobSchedulingService(
    SchedulerDbContext dbContext,
    IJobTriggerScheduler triggerScheduler,
    TimeProvider timeProvider,
    ILogger<JobSchedulingService> logger) : IJobSchedulingService
{
    public async Task<bool> ScheduleJobAsync(
        Guid jobId,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        var job = await dbContext.Jobs.SingleOrDefaultAsync(job => job.Id == jobId, cancellationToken);
        if (job is null || job.IsDeleted || (!force && job.ScheduledTriggerId is not null))
        {
            return false;
        }

        if (force && job.ScheduledTriggerId is not null)
        {
            var obsoleteTriggerId = job.ScheduledTriggerId;
            job.ScheduledTriggerId = null;
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await CancelScheduledTriggerAsync(obsoleteTriggerId, cancellationToken);
            }
            catch (DbUpdateConcurrencyException exception)
            {
                await dbContext.Entry(job).ReloadAsync(cancellationToken);
                LogForcedRecoveryRace(logger, exception, jobId);
                return false;
            }
        }

        var version = job.ScheduleVersion;
        var triggerScheduledForUtc = job.NextRunAtUtc;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var scheduledForUtc = job.NextRunAtUtc <= now
            ? now
            : job.NextRunAtUtc;

        string? triggerId = null;
        try
        {
            triggerId = await triggerScheduler.ScheduleAsync(
                new JobTrigger(job.Id, version, triggerScheduledForUtc),
                scheduledForUtc,
                cancellationToken);

            await dbContext.Entry(job).ReloadAsync(cancellationToken);
            if (!job.IsDeleted &&
                job.ScheduleVersion == version &&
                job.NextRunAtUtc == triggerScheduledForUtc &&
                job.ScheduledTriggerId is null)
            {
                job.ScheduledTriggerId = triggerId;
                await dbContext.SaveChangesAsync(cancellationToken);
                return true;
            }

            await CancelScheduledTriggerAsync(triggerId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            if (triggerId is not null)
            {
                await CancelScheduledTriggerAsync(triggerId, cancellationToken);
            }

            await dbContext.Entry(job).ReloadAsync(cancellationToken);
            LogStaleTriggerDiscarded(logger, exception, jobId);
        }
        catch (Exception exception)
        {
            if (triggerId is not null)
            {
                await CancelScheduledTriggerAsync(triggerId, cancellationToken);
            }

            job.ScheduledTriggerId = null;
            LogSchedulingFailed(logger, exception, jobId);
        }

        return false;
    }

    public async Task CancelScheduledTriggerAsync(
        string? triggerId,
        CancellationToken cancellationToken = default)
    {
        if (triggerId is null)
        {
            return;
        }

        try
        {
            await triggerScheduler.CancelAsync(triggerId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogCancellationFailed(logger, exception, triggerId);
        }
    }

    [LoggerMessage(LogLevel.Information,
        "Job {JobId} changed during forced recovery; a later pass will re-evaluate it.")]
    private static partial void LogForcedRecoveryRace(ILogger logger, Exception exception, Guid jobId);

    [LoggerMessage(LogLevel.Information,
        "Job {JobId} changed while its trigger was being scheduled; the stale trigger was discarded.")]
    private static partial void LogStaleTriggerDiscarded(ILogger logger, Exception exception, Guid jobId);

    [LoggerMessage(LogLevel.Warning, "Could not schedule job {JobId}; recovery will retry it.")]
    private static partial void LogSchedulingFailed(ILogger logger, Exception exception, Guid jobId);

    [LoggerMessage(LogLevel.Warning, "Could not cancel scheduled job trigger {TriggerId}.")]
    private static partial void LogCancellationFailed(ILogger logger, Exception exception, string triggerId);
}
