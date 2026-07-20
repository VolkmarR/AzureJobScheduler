namespace AzureJobScheduler.Web.Scheduling;

public interface IJobSchedulingService
{
    Task<bool> ScheduleJobAsync(Guid jobId, bool force = false, CancellationToken cancellationToken = default);
    Task CancelScheduledMessageAsync(long? sequenceNumber, CancellationToken cancellationToken = default);
}
