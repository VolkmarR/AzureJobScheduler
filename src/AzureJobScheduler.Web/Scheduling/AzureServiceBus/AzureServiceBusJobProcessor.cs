using Azure.Messaging.ServiceBus;

namespace AzureJobScheduler.Web.Scheduling.AzureServiceBus;

public sealed class AzureServiceBusJobProcessor(
    ServiceBusClient client,
    ServiceBusOptions options,
    IServiceScopeFactory scopeFactory,
    ILogger<AzureServiceBusJobProcessor> logger) : BackgroundService
{
    private ServiceBusProcessor? processor;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        processor = client.CreateProcessor(options.QueueName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = 1
        });
        processor.ProcessMessageAsync += ProcessMessageAsync;
        processor.ProcessErrorAsync += ProcessErrorAsync;

        try
        {
            await processor.StartProcessingAsync(stoppingToken);
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Azure Service Bus processor stopped unexpectedly.");
        }
        finally
        {
            if (processor is not null)
            {
                await processor.StopProcessingAsync(CancellationToken.None);
            }
        }
    }

    private async Task ProcessMessageAsync(ProcessMessageEventArgs args)
    {
        JobTrigger? trigger;
        try
        {
            trigger = args.Message.Body.ToObjectFromJson<JobTrigger>();
            if (trigger is null || trigger.JobId == Guid.Empty || trigger.ScheduleVersion < 1 ||
                trigger.ScheduledForUtc.Kind != DateTimeKind.Utc)
            {
                throw new InvalidDataException("The job trigger fields are invalid.");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Dead-lettering malformed job trigger {MessageId}.", args.Message.MessageId);
            await args.DeadLetterMessageAsync(args.Message, "InvalidJobTrigger", exception.Message, args.CancellationToken);
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<JobTriggerHandler>();
            await handler.HandleAsync(trigger, args.CancellationToken);
            await args.CompleteMessageAsync(args.Message, args.CancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Processing job trigger {MessageId} failed; abandoning it.", args.Message.MessageId);
            await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);
        }
    }

    private Task ProcessErrorAsync(ProcessErrorEventArgs args)
    {
        logger.LogError(args.Exception, "Service Bus error from {ErrorSource} on {EntityPath}.", args.ErrorSource, args.EntityPath);
        return Task.CompletedTask;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (processor is not null)
        {
            await processor.DisposeAsync();
        }
    }
}
