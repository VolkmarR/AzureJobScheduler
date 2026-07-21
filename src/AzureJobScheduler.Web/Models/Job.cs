namespace AzureJobScheduler.Web.Models;

public sealed class Job
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string NormalizedName { get; set; }
    public int IntervalMinutes { get; set; }
    public int ScheduleVersion { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTime NextRunAtUtc { get; set; }
    public string? ScheduledTriggerId { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public ICollection<JobExecution> Executions { get; set; } = [];
}
