using Azure.Messaging.ServiceBus;

namespace AzureJobScheduler.Web.Scheduling.AzureServiceBus;

internal static class AzureServiceBusSchedulingExtensions
{
    public static IServiceCollection AddAzureServiceBusScheduling(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var options = configuration.GetSection("ServiceBus").Get<ServiceBusOptions>()
            ?? throw new InvalidOperationException("ServiceBus configuration is missing.");
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            throw new InvalidOperationException("ServiceBus:ConnectionString is required.");
        }

        if (string.IsNullOrWhiteSpace(options.QueueName))
        {
            throw new InvalidOperationException("ServiceBus:QueueName is required.");
        }

        services.AddSingleton(options);
        services.AddSingleton(_ => new ServiceBusClient(
            options.ConnectionString,
            new ServiceBusClientOptions
            {
                RetryOptions =
                {
                    MaxRetries = 1,
                    TryTimeout = TimeSpan.FromSeconds(5)
                }
            }));
        services.AddSingleton(serviceProvider =>
            serviceProvider.GetRequiredService<ServiceBusClient>().CreateSender(options.QueueName));
        services.AddSingleton<IAzureServiceBusProcessorFactory, AzureServiceBusProcessorFactory>();
        services.AddSingleton<IJobTriggerScheduler, AzureServiceBusJobTriggerScheduler>();
        services.Configure<HostOptions>(options =>
            options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.StopHost);
        services.AddHostedService<AzureServiceBusJobProcessor>();
        return services;
    }
}
