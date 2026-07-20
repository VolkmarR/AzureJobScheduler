namespace AzureJobScheduler.Web.Models;

public sealed class JobExecution
{
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public int ScheduleVersion { get; set; }
    public DateTime ScheduledForUtc { get; set; }
    public DateTime ExecutedAtUtc { get; set; }
    public required Job Job { get; set; }
}
