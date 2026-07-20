namespace AzureJobScheduler.Web.Scheduling;

public sealed class UnavailableJobMessageScheduler : IJobMessageScheduler
{
    private static InvalidOperationException Disabled() =>
        new("Azure Service Bus integration is disabled.");

    public Task<long> ScheduleAsync(
        JobTriggerMessage message,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default) => Task.FromException<long>(Disabled());

    public Task CancelAsync(long sequenceNumber, CancellationToken cancellationToken = default) =>
        Task.FromException(Disabled());
}
