namespace AzureJobScheduler.Web.Contracts;

public sealed record JobInput(string? Name, int IntervalMinutes);

public sealed record JobDto(
    Guid Id,
    string Name,
    int IntervalMinutes,
    DateTime NextRunAtUtc,
    bool IsSchedulingPending);

public sealed record JobExecutionDto(
    Guid Id,
    Guid JobId,
    string JobName,
    bool IsJobDeleted,
    DateTime ScheduledForUtc,
    DateTime ExecutedAtUtc,
    TimeSpan Delay);
