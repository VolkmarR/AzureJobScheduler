using Azure.Messaging.ServiceBus;

namespace AzureJobScheduler.Web.Scheduling.AzureServiceBus;

internal sealed partial class AzureServiceBusJobProcessor(
    IAzureServiceBusProcessorFactory processorFactory,
    IServiceScopeFactory scopeFactory,
    ILogger<AzureServiceBusJobProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var processor = processorFactory.Create();
        processor.ProcessMessageAsync += ProcessMessageAsync;
        processor.ProcessErrorAsync += ProcessErrorAsync;

        var started = false;
        try
        {
            await processor.StartProcessingAsync(stoppingToken);
            started = true;
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            if (started)
            {
                await processor.StopProcessingAsync(CancellationToken.None);
            }
        }
    }

    private Task ProcessMessageAsync(ProcessMessageEventArgs args) =>
        ProcessMessageAsync(new AzureServiceBusMessageContext(args));

    internal async Task ProcessMessageAsync(IAzureServiceBusMessageContext message)
    {
        JobTrigger? trigger;
        try
        {
            trigger = message.DeserializeTrigger();
            if (trigger is null || trigger.JobId == Guid.Empty || trigger.ScheduleVersion < 1 ||
                trigger.ScheduledForUtc.Kind != DateTimeKind.Utc)
            {
                throw new InvalidDataException("The job trigger fields are invalid.");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMalformedTrigger(logger, exception, message.MessageId);
            await message.DeadLetterAsync("InvalidJobTrigger", exception.Message);
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<JobTriggerHandler>();
            await handler.HandleAsync(trigger, message.CancellationToken);
            await message.CompleteAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogProcessingFailed(logger, exception, message.MessageId);
            await message.AbandonAsync();
        }
    }

    private Task ProcessErrorAsync(ProcessErrorEventArgs args)
    {
        LogServiceBusError(logger, args.Exception, args.ErrorSource, args.EntityPath);
        return Task.CompletedTask;
    }

    [LoggerMessage(LogLevel.Warning, "Dead-lettering malformed job trigger {MessageId}.")]
    private static partial void LogMalformedTrigger(ILogger logger, Exception exception, string messageId);

    [LoggerMessage(LogLevel.Error, "Processing job trigger {MessageId} failed; abandoning it.")]
    private static partial void LogProcessingFailed(ILogger logger, Exception exception, string messageId);

    [LoggerMessage(LogLevel.Error, "Service Bus error from {ErrorSource} on {EntityPath}.")]
    private static partial void LogServiceBusError(
        ILogger logger,
        Exception exception,
        ServiceBusErrorSource errorSource,
        string entityPath);
}
