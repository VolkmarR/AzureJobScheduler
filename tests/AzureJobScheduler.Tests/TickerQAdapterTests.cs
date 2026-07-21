using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Scheduling.TickerQ;
using AzureJobScheduler.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    public async Task Core_adapter_delivers_a_typed_trigger_to_the_shared_handler()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddDbContext<SchedulerDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IJobSchedulingService, JobSchedulingService>();
        builder.Services.AddScoped<IJobService, JobService>();
        builder.Services.AddScoped<JobTriggerHandler>();
        builder.Services.AddTickerQScheduling();
        using var host = builder.Build();
        host.UseTickerQ();
        await host.StartAsync();

        try
        {
            JobDto job;
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
                await dbContext.Database.EnsureCreatedAsync();
                job = await scope.ServiceProvider.GetRequiredService<IJobService>()
                    .CreateJobAsync(new JobInput($"TickerQ delivery {Guid.NewGuid():N}", 1));
                var scheduler = scope.ServiceProvider.GetRequiredService<IJobTriggerScheduler>();
                await scheduler.ScheduleAsync(
                    new JobTrigger(job.Id, 1, job.NextRunAtUtc),
                    DateTime.UtcNow.AddMilliseconds(250));
            }

            var delivered = false;
            for (var attempt = 0; attempt < 50; attempt++)
            {
                await Task.Delay(100);
                await using var scope = host.Services.CreateAsyncScope();
                delivered = await scope.ServiceProvider.GetRequiredService<SchedulerDbContext>()
                    .JobExecutions.AnyAsync(execution => execution.JobId == job.Id);
                if (delivered)
                {
                    break;
                }
            }

            Assert.True(delivered, "TickerQ did not deliver the trigger within five seconds.");
            await using var cleanupScope = host.Services.CreateAsyncScope();
            Assert.True(await cleanupScope.ServiceProvider.GetRequiredService<IJobService>()
                .DeleteJobAsync(job.Id));
        }
        finally
        {
            await host.StopAsync();
        }
    }
}
