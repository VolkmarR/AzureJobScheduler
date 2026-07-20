using AzureJobScheduler.Web.Scheduling;

namespace AzureJobScheduler.Tests;

internal sealed class TestJobMessageScheduler : IJobMessageScheduler
{
    private long nextSequenceNumber = 100;
    public List<(JobTriggerMessage Message, DateTime EnqueueAtUtc)> Scheduled { get; } = [];
    public List<long> Cancelled { get; } = [];
    public bool FailScheduling { get; set; }

    public Task<long> ScheduleAsync(
        JobTriggerMessage message,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default)
    {
        if (FailScheduling)
        {
            throw new InvalidOperationException("Simulated broker failure.");
        }

        Scheduled.Add((message, scheduledForUtc));
        return Task.FromResult(nextSequenceNumber++);
    }

    public Task CancelAsync(long sequenceNumber, CancellationToken cancellationToken = default)
    {
        Cancelled.Add(sequenceNumber);
        return Task.CompletedTask;
    }
}
