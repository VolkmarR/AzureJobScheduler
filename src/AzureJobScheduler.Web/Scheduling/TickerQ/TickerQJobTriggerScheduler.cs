using TickerQ.Utilities.Entities;
using TickerQ.Utilities.Interfaces.Managers;

namespace AzureJobScheduler.Web.Scheduling.TickerQ;

internal sealed class TickerQJobTriggerScheduler(
    ITimeTickerManager<TimeTickerEntity> timeTickerManager) : IJobTriggerScheduler
{
    internal const string TriggerIdPrefix = "tickerq:";

    public bool RequiresStartupRescheduling => true;

    public bool OwnsTrigger(string triggerId) => TryParseTickerId(triggerId, out _);

    public async Task<string> ScheduleAsync(
        JobTrigger trigger,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default)
    {
        var result = await timeTickerManager.AddAsync<TickerQJobTriggerFunction, JobTrigger>(
            scheduledForUtc,
            trigger,
            cancellationToken);
        if (!result.IsSucceeded || result.Result is null)
        {
            throw new InvalidOperationException("TickerQ could not schedule the job trigger.", result.Exception);
        }

        return $"{TriggerIdPrefix}{result.Result.Id:N}";
    }

    public async Task CancelAsync(string triggerId, CancellationToken cancellationToken = default)
    {
        if (!TryParseTickerId(triggerId, out var tickerId))
        {
            return;
        }

        var result = await timeTickerManager.DeleteAsync(tickerId, cancellationToken);
        if (!result.IsSucceeded)
        {
            throw new InvalidOperationException("TickerQ could not cancel the job trigger.", result.Exception);
        }
    }

    internal static bool TryParseTickerId(string triggerId, out Guid tickerId)
    {
        tickerId = default;
        return triggerId.StartsWith(TriggerIdPrefix, StringComparison.Ordinal) &&
               Guid.TryParseExact(triggerId[TriggerIdPrefix.Length..], "N", out tickerId);
    }
}
