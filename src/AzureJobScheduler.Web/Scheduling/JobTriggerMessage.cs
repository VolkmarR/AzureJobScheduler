namespace AzureJobScheduler.Web.Scheduling;

public sealed record JobTriggerMessage(Guid JobId, int ScheduleVersion, DateTime ScheduledForUtc);
