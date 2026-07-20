using Azure.Messaging.ServiceBus;

namespace AzureJobScheduler.Web.Scheduling;

public sealed class AzureServiceBusJobMessageScheduler(ServiceBusSender sender) : IJobMessageScheduler
{
    public Task<long> ScheduleAsync(
        JobTriggerMessage message,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default)
    {
        var serviceBusMessage = new ServiceBusMessage(BinaryData.FromObjectAsJson(message))
        {
            ContentType = "application/json",
            Subject = "job-trigger",
            MessageId = $"{message.JobId:N}:{message.ScheduleVersion}:{message.ScheduledForUtc.Ticks}"
        };

        return sender.ScheduleMessageAsync(
            serviceBusMessage,
            new DateTimeOffset(DateTime.SpecifyKind(scheduledForUtc, DateTimeKind.Utc)),
            cancellationToken);
    }

    public Task CancelAsync(long sequenceNumber, CancellationToken cancellationToken = default) =>
        sender.CancelScheduledMessageAsync(sequenceNumber, cancellationToken);
}
