namespace AzureJobScheduler.Web.Scheduling;

public sealed class ServiceBusOptions
{
    public bool Enabled { get; set; } = true;
    public required string ConnectionString { get; set; }
    public string QueueName { get; set; } = "scheduled-jobs";
}
