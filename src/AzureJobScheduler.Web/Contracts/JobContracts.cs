namespace AzureJobScheduler.Web.Contracts;

public static class JobConstraints
{
    public const int MaximumNameLength = 100;
    public const int MinimumIntervalMinutes = 1;
    public const int MaximumIntervalMinutes = 525_600;
}

public static class ExecutionPaging
{
    public const int DefaultPageSize = 50;
    public const int MaximumPageSize = 200;
}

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

public sealed record JobExecutionPage(
    IReadOnlyList<JobExecutionDto> Items,
    int Page,
    int PageSize,
    bool HasPreviousPage,
    bool HasNextPage);
