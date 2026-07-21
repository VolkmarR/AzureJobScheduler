using TickerQ.DependencyInjection;

namespace AzureJobScheduler.Web.Scheduling.TickerQ;

internal static class TickerQSchedulingExtensions
{
    public static IServiceCollection AddTickerQScheduling(this IServiceCollection services)
    {
        services.AddTickerQ();
        services.MapTicker<TickerQJobTriggerFunction, JobTrigger>();
        services.AddSingleton<IJobTriggerScheduler, TickerQJobTriggerScheduler>();
        return services;
    }
}
