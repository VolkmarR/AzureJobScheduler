using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Scheduling.TickerQ;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TickerQ.DependencyInjection;

namespace AzureJobScheduler.Tests;

public sealed class TickerQAdapterTests
{
    [Fact]
    public async Task Core_adapter_schedules_and_cancels_a_typed_one_shot_ticker()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddTickerQScheduling();
        using var host = builder.Build();
        host.UseTickerQ();
        await host.StartAsync();

        try
        {
            var scheduler = host.Services.GetRequiredService<IJobTriggerScheduler>();
            var scheduledForUtc = DateTime.UtcNow.AddHours(1);
            var triggerId = await scheduler.ScheduleAsync(
                new JobTrigger(Guid.NewGuid(), 1, scheduledForUtc),
                scheduledForUtc);

            Assert.StartsWith("tickerq:", triggerId);
            Assert.True(TickerQJobTriggerScheduler.TryParseTickerId(triggerId, out _));
            await scheduler.CancelAsync(triggerId);
        }
        finally
        {
            await host.StopAsync();
        }
    }
}
