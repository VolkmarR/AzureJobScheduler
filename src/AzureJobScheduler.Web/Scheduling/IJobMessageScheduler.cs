namespace AzureJobScheduler.Web.Scheduling;

public interface IJobMessageScheduler
{
    Task<long> ScheduleAsync(
        JobTriggerMessage message,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default);

    Task CancelAsync(long sequenceNumber, CancellationToken cancellationToken = default);
}
