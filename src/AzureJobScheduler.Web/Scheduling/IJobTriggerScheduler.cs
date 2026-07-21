namespace AzureJobScheduler.Web.Scheduling;

public interface IJobTriggerScheduler
{
    bool RequiresStartupRescheduling { get; }

    bool OwnsTrigger(string triggerId);

    Task<string> ScheduleAsync(
        JobTrigger trigger,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default);

    Task CancelAsync(string triggerId, CancellationToken cancellationToken = default);
}
