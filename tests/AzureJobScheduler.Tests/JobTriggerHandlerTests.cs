using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AzureJobScheduler.Tests;

public sealed class JobTriggerHandlerTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 7, 21, 8, 0, 0, TimeSpan.Zero);
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private SchedulerDbContext dbContext = null!;
    private TestTimeProvider timeProvider = null!;
    private TestJobMessageScheduler messageScheduler = null!;
    private IJobSchedulingService schedulingService = null!;
    private JobService jobService = null!;
    private JobTriggerHandler handler = null!;

    private async Task InitializeAsync()
    {
        await connection.OpenAsync();
        dbContext = new SchedulerDbContext(
            new DbContextOptionsBuilder<SchedulerDbContext>().UseSqlite(connection).Options);
        await dbContext.Database.EnsureCreatedAsync();
        timeProvider = new TestTimeProvider(Start);
        messageScheduler = new TestJobMessageScheduler();
        schedulingService = new JobSchedulingService(
            dbContext,
            messageScheduler,
            timeProvider,
            NullLogger<JobSchedulingService>.Instance);
        jobService = new JobService(dbContext, timeProvider, schedulingService);
        handler = new JobTriggerHandler(dbContext, schedulingService, timeProvider);
    }

    [Fact]
    public async Task Current_trigger_records_once_and_schedules_from_execution_time()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Recurring", 5));
        var trigger = messageScheduler.Scheduled.Single().Message;
        timeProvider.UtcNow = Start.AddMinutes(7);

        Assert.Equal(JobTriggerResult.Executed, await handler.HandleAsync(trigger));
        Assert.Equal(JobTriggerResult.Ignored, await handler.HandleAsync(trigger));

        var execution = await dbContext.JobExecutions.SingleAsync();
        var entity = await dbContext.Jobs.SingleAsync();
        Assert.Equal(trigger.ScheduledForUtc, execution.ScheduledForUtc);
        Assert.Equal(timeProvider.UtcNow.UtcDateTime, execution.ExecutedAtUtc);
        Assert.Equal(timeProvider.UtcNow.UtcDateTime.AddMinutes(5), entity.NextRunAtUtc);
        Assert.Equal(2, messageScheduler.Scheduled.Count);
    }

    [Fact]
    public async Task Old_version_and_deleted_job_triggers_are_ignored()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Mutable", 5));
        var oldTrigger = messageScheduler.Scheduled.Single().Message;
        await jobService.UpdateJobAsync(job.Id, new JobInput("Mutable", 10));

        Assert.Equal(JobTriggerResult.Ignored, await handler.HandleAsync(oldTrigger));

        var currentTrigger = messageScheduler.Scheduled.Last().Message;
        await jobService.DeleteJobAsync(job.Id);
        Assert.Equal(JobTriggerResult.Ignored, await handler.HandleAsync(currentTrigger));
        Assert.Empty(await dbContext.JobExecutions.ToListAsync());
    }

    [Fact]
    public async Task Scheduling_failure_after_execution_leaves_next_run_pending_for_recovery()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Recoverable", 5));
        var trigger = messageScheduler.Scheduled.Single().Message;
        messageScheduler.FailScheduling = true;
        timeProvider.UtcNow = Start.AddMinutes(5);

        Assert.Equal(JobTriggerResult.Executed, await handler.HandleAsync(trigger));
        Assert.Null((await dbContext.Jobs.SingleAsync()).ScheduledMessageSequenceNumber);

        messageScheduler.FailScheduling = false;
        Assert.True(await schedulingService.ScheduleJobAsync(job.Id));
        Assert.NotNull((await dbContext.Jobs.SingleAsync()).ScheduledMessageSequenceNumber);
    }

    public async ValueTask DisposeAsync()
    {
        if (dbContext is not null)
        {
            await dbContext.DisposeAsync();
        }

        await connection.DisposeAsync();
    }
}
