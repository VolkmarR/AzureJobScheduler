using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Scheduling;

public enum JobTriggerResult
{
    Ignored,
    Executed
}

public sealed class JobTriggerHandler(
    SchedulerDbContext dbContext,
    IJobSchedulingService schedulingService,
    TimeProvider timeProvider)
{
    public async Task<JobTriggerResult> HandleAsync(
        JobTrigger trigger,
        CancellationToken cancellationToken = default)
    {
        var job = await dbContext.Jobs.SingleOrDefaultAsync(job => job.Id == trigger.JobId, cancellationToken);
        if (job is null || job.IsDeleted || job.ScheduleVersion != trigger.ScheduleVersion ||
            job.NextRunAtUtc != trigger.ScheduledForUtc)
        {
            return JobTriggerResult.Ignored;
        }

        if (await dbContext.JobExecutions.AnyAsync(execution =>
                execution.JobId == trigger.JobId &&
                execution.ScheduleVersion == trigger.ScheduleVersion &&
                execution.ScheduledForUtc == trigger.ScheduledForUtc,
                cancellationToken))
        {
            return JobTriggerResult.Ignored;
        }

        var executedAtUtc = UtcTimestamp.From(timeProvider.GetUtcNow());
        dbContext.JobExecutions.Add(new JobExecution
        {
            Id = Guid.NewGuid(),
            JobId = job.Id,
            Job = job,
            ScheduleVersion = job.ScheduleVersion,
            ScheduledForUtc = trigger.ScheduledForUtc,
            ExecutedAtUtc = executedAtUtc
        });
        job.NextRunAtUtc = executedAtUtc.AddMinutes(job.IntervalMinutes);
        job.ScheduledTriggerId = null;
        job.UpdatedAtUtc = executedAtUtc;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.ChangeTracker.Clear();
            return JobTriggerResult.Ignored;
        }
        catch (DbUpdateException exception) when (
            exception.IsUniqueConstraintViolation(SchedulerDbContext.JobExecutionOccurrenceIndex))
        {
            dbContext.ChangeTracker.Clear();
            return JobTriggerResult.Ignored;
        }

        await schedulingService.ScheduleJobAsync(job.Id, cancellationToken: cancellationToken);
        return JobTriggerResult.Executed;
    }
}
