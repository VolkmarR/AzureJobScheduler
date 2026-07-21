using System.Globalization;
using Azure.Messaging.ServiceBus;

namespace AzureJobScheduler.Web.Scheduling.AzureServiceBus;

public sealed class AzureServiceBusJobTriggerScheduler(ServiceBusSender sender) : IJobTriggerScheduler
{
    internal const string TriggerIdPrefix = "azure-service-bus:";

    public bool RequiresStartupRescheduling => false;

    public bool OwnsTrigger(string triggerId) => TryParseSequenceNumber(triggerId, out _);

    public async Task<string> ScheduleAsync(
        JobTrigger trigger,
        DateTime scheduledForUtc,
        CancellationToken cancellationToken = default)
    {
        var serviceBusMessage = new ServiceBusMessage(BinaryData.FromObjectAsJson(trigger))
        {
            ContentType = "application/json",
            Subject = "job-trigger",
            MessageId = $"{trigger.JobId:N}:{trigger.ScheduleVersion}:{trigger.ScheduledForUtc.Ticks}"
        };

        var sequenceNumber = await sender.ScheduleMessageAsync(
            serviceBusMessage,
            new DateTimeOffset(DateTime.SpecifyKind(scheduledForUtc, DateTimeKind.Utc)),
            cancellationToken);
        return $"{TriggerIdPrefix}{sequenceNumber.ToString(CultureInfo.InvariantCulture)}";
    }

    public Task CancelAsync(string triggerId, CancellationToken cancellationToken = default)
    {
        if (!TryParseSequenceNumber(triggerId, out var sequenceNumber))
        {
            return Task.CompletedTask;
        }

        return sender.CancelScheduledMessageAsync(sequenceNumber, cancellationToken);
    }

    internal static bool TryParseSequenceNumber(string triggerId, out long sequenceNumber)
    {
        sequenceNumber = default;
        var value = triggerId.StartsWith(TriggerIdPrefix, StringComparison.Ordinal)
            ? triggerId[TriggerIdPrefix.Length..]
            : triggerId;

        return !value.Contains(':') &&
               long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out sequenceNumber);
    }
}
