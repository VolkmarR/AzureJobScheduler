namespace AzureJobScheduler.Web.Scheduling;

public sealed record SchedulingProviderInfo(SchedulingProvider Provider, string DisplayName)
{
    public static SchedulingProviderInfo From(SchedulingProvider provider) => provider switch
    {
        SchedulingProvider.AzureServiceBus => new(provider, "Azure Service Bus"),
        SchedulingProvider.TickerQ => new(provider, "TickerQ Core"),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "Unknown scheduling provider.")
    };
}
