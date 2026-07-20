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
        JobTriggerMessage message,
        CancellationToken cancellationToken = default)
    {
        var job = await dbContext.Jobs.SingleOrDefaultAsync(job => job.Id == message.JobId, cancellationToken);
        if (job is null || job.IsDeleted || job.ScheduleVersion != message.ScheduleVersion ||
            job.NextRunAtUtc != message.ScheduledForUtc)
        {
            return JobTriggerResult.Ignored;
        }

        if (await dbContext.JobExecutions.AnyAsync(execution =>
                execution.JobId == message.JobId &&
                execution.ScheduleVersion == message.ScheduleVersion &&
                execution.ScheduledForUtc == message.ScheduledForUtc,
                cancellationToken))
        {
            return JobTriggerResult.Ignored;
        }

        var executedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        dbContext.JobExecutions.Add(new JobExecution
        {
            Id = Guid.NewGuid(),
            JobId = job.Id,
            Job = job,
            ScheduleVersion = job.ScheduleVersion,
            ScheduledForUtc = message.ScheduledForUtc,
            ExecutedAtUtc = executedAtUtc
        });
        job.NextRunAtUtc = executedAtUtc.AddMinutes(job.IntervalMinutes);
        job.ScheduledMessageSequenceNumber = null;
        job.UpdatedAtUtc = executedAtUtc;
        await dbContext.SaveChangesAsync(cancellationToken);

        await schedulingService.ScheduleJobAsync(job.Id, cancellationToken: cancellationToken);
        return JobTriggerResult.Executed;
    }
}
