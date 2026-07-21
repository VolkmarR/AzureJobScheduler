using AzureJobScheduler.Web.Scheduling;

namespace AzureJobScheduler.Tests;

internal sealed class TestJobTriggerScheduler : IJobTriggerScheduler
{
    private int nextTriggerId = 100;
    public List<(JobTrigger Trigger, DateTime EnqueueAtUtc)> Scheduled { get; } = [];
    public List<string> Cancelled { get; } = [];
    public bool FailScheduling { get; set; }
    public bool RequiresStartupRescheduling { get; set; }
    public Func<JobTrigger, DateTime, CancellationToken, Task>? BeforeReturn { get; set; }

    public bool OwnsTrigger(string triggerId) => triggerId.StartsWith("test:", StringComparison.Ordinal);

    public async Task<string> ScheduleAsync(
        JobTrigger trigger,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default)
    {
        if (FailScheduling)
        {
            throw new InvalidOperationException("Simulated scheduler failure.");
        }

        Scheduled.Add((trigger, scheduledForUtc));
        if (BeforeReturn is not null)
        {
            await BeforeReturn(trigger, scheduledForUtc, cancellationToken);
        }

        return $"test:{nextTriggerId++}";
    }

    public Task CancelAsync(string triggerId, CancellationToken cancellationToken = default)
    {
        Cancelled.Add(triggerId);
        return Task.CompletedTask;
    }
}
