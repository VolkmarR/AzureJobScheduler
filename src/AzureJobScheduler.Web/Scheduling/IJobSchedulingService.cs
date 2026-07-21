namespace AzureJobScheduler.Web.Scheduling;

public interface IJobSchedulingService
{
    Task<bool> ScheduleJobAsync(Guid jobId, bool force = false, CancellationToken cancellationToken = default);
    Task CancelScheduledTriggerAsync(string? triggerId, CancellationToken cancellationToken = default);
}
