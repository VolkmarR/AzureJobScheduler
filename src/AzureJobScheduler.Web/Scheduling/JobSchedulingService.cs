using AzureJobScheduler.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Scheduling;

public sealed class JobSchedulingService(
    SchedulerDbContext dbContext,
    IJobMessageScheduler messageScheduler,
    TimeProvider timeProvider,
    ILogger<JobSchedulingService> logger) : IJobSchedulingService
{
    public async Task<bool> ScheduleJobAsync(
        Guid jobId,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        var job = await dbContext.Jobs.SingleOrDefaultAsync(job => job.Id == jobId, cancellationToken);
        if (job is null || job.IsDeleted || (!force && job.ScheduledMessageSequenceNumber is not null))
        {
            return false;
        }

        if (force && job.ScheduledMessageSequenceNumber is not null)
        {
            job.ScheduledMessageSequenceNumber = null;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var version = job.ScheduleVersion;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var scheduledForUtc = job.NextRunAtUtc <= now
            ? now
            : job.NextRunAtUtc;

        try
        {
            var sequenceNumber = await messageScheduler.ScheduleAsync(
                new JobTriggerMessage(job.Id, version, job.NextRunAtUtc),
                scheduledForUtc,
                cancellationToken);

            if (!job.IsDeleted && job.ScheduleVersion == version)
            {
                job.ScheduledMessageSequenceNumber = sequenceNumber;
                await dbContext.SaveChangesAsync(cancellationToken);
                return true;
            }

            await CancelScheduledMessageAsync(sequenceNumber, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            job.ScheduledMessageSequenceNumber = null;
            logger.LogWarning(exception, "Could not schedule job {JobId}; recovery will retry it.", jobId);
        }

        return false;
    }

    public async Task CancelScheduledMessageAsync(
        long? sequenceNumber,
        CancellationToken cancellationToken = default)
    {
        if (sequenceNumber is null)
        {
            return;
        }

        try
        {
            await messageScheduler.CancelAsync(sequenceNumber.Value, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not cancel scheduled Service Bus message {SequenceNumber}.", sequenceNumber);
        }
    }
}
