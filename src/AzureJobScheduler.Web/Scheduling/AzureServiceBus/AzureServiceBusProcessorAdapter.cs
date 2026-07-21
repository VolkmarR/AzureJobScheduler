using Azure.Messaging.ServiceBus;

namespace AzureJobScheduler.Web.Scheduling.AzureServiceBus;

internal interface IAzureServiceBusProcessorFactory
{
    IAzureServiceBusProcessor Create();
}

internal interface IAzureServiceBusProcessor : IAsyncDisposable
{
    event Func<ProcessMessageEventArgs, Task> ProcessMessageAsync;
    event Func<ProcessErrorEventArgs, Task> ProcessErrorAsync;

    Task StartProcessingAsync(CancellationToken cancellationToken);
    Task StopProcessingAsync(CancellationToken cancellationToken);
}

internal interface IAzureServiceBusMessageContext
{
    string MessageId { get; }
    CancellationToken CancellationToken { get; }

    JobTrigger? DeserializeTrigger();
    Task CompleteAsync();
    Task AbandonAsync();
    Task DeadLetterAsync(string reason, string description);
}

internal sealed class AzureServiceBusProcessorFactory(
    ServiceBusClient client,
    ServiceBusOptions options) : IAzureServiceBusProcessorFactory
{
    public IAzureServiceBusProcessor Create() => new AzureServiceBusProcessorAdapter(
        client.CreateProcessor(options.QueueName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = 1
        }));
}

internal sealed class AzureServiceBusProcessorAdapter(
    ServiceBusProcessor processor) : IAzureServiceBusProcessor
{
    public event Func<ProcessMessageEventArgs, Task> ProcessMessageAsync
    {
        add => processor.ProcessMessageAsync += value;
        remove => processor.ProcessMessageAsync -= value;
    }

    public event Func<ProcessErrorEventArgs, Task> ProcessErrorAsync
    {
        add => processor.ProcessErrorAsync += value;
        remove => processor.ProcessErrorAsync -= value;
    }

    public Task StartProcessingAsync(CancellationToken cancellationToken) =>
        processor.StartProcessingAsync(cancellationToken);

    public Task StopProcessingAsync(CancellationToken cancellationToken) =>
        processor.StopProcessingAsync(cancellationToken);

    public ValueTask DisposeAsync() => processor.DisposeAsync();
}

internal sealed class AzureServiceBusMessageContext(
    ProcessMessageEventArgs args) : IAzureServiceBusMessageContext
{
    public string MessageId => args.Message.MessageId;
    public CancellationToken CancellationToken => args.CancellationToken;

    public JobTrigger? DeserializeTrigger() => args.Message.Body.ToObjectFromJson<JobTrigger>();

    public Task CompleteAsync() =>
        args.CompleteMessageAsync(args.Message, args.CancellationToken);

    public Task AbandonAsync() =>
        args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);

    public Task DeadLetterAsync(string reason, string description) =>
        args.DeadLetterMessageAsync(args.Message, reason, description, args.CancellationToken);
}
