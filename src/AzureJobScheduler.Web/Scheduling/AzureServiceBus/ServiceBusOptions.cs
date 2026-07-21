namespace AzureJobScheduler.Web.Scheduling.AzureServiceBus;

public sealed class ServiceBusOptions
{
    public required string ConnectionString { get; set; }
    public string QueueName { get; set; } = "scheduled-jobs";
}
