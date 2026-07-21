namespace AzureJobScheduler.Web.Scheduling;

public sealed class JobSchedulingOptions
{
    public const string SectionName = "Scheduling";

    public SchedulingProvider Provider { get; set; } = SchedulingProvider.AzureServiceBus;
}
