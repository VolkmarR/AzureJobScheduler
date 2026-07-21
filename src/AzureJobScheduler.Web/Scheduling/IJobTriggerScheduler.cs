namespace AzureJobScheduler.Web.Scheduling;

public interface IJobTriggerScheduler
{
    Task<string> ScheduleAsync(
        JobTrigger trigger,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default);

    Task CancelAsync(string triggerId, CancellationToken cancellationToken = default);
}
