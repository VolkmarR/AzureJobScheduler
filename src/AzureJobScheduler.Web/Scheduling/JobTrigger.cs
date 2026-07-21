namespace AzureJobScheduler.Web.Scheduling;

public sealed record JobTrigger(Guid JobId, int ScheduleVersion, DateTime ScheduledForUtc);
