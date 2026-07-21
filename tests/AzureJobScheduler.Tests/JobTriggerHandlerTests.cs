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
    private TestJobTriggerScheduler triggerScheduler = null!;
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
        triggerScheduler = new TestJobTriggerScheduler();
        schedulingService = new JobSchedulingService(
            dbContext,
            triggerScheduler,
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
        var trigger = triggerScheduler.Scheduled.Single().Trigger;
        timeProvider.UtcNow = Start.AddMinutes(7);

        Assert.Equal(JobTriggerResult.Executed, await handler.HandleAsync(trigger));
        Assert.Equal(JobTriggerResult.Ignored, await handler.HandleAsync(trigger));

        var execution = await dbContext.JobExecutions.SingleAsync();
        var entity = await dbContext.Jobs.SingleAsync();
        Assert.Equal(trigger.ScheduledForUtc, execution.ScheduledForUtc);
        Assert.Equal(timeProvider.UtcNow.UtcDateTime, execution.ExecutedAtUtc);
        Assert.Equal(timeProvider.UtcNow.UtcDateTime.AddMinutes(5), entity.NextRunAtUtc);
        Assert.Equal(2, triggerScheduler.Scheduled.Count);
    }

    [Fact]
    public async Task Old_version_and_deleted_job_triggers_are_ignored()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Mutable", 5));
        var oldTrigger = triggerScheduler.Scheduled.Single().Trigger;
        await jobService.UpdateJobAsync(job.Id, new JobInput("Mutable", 10));

        Assert.Equal(JobTriggerResult.Ignored, await handler.HandleAsync(oldTrigger));

        var currentTrigger = triggerScheduler.Scheduled.Last().Trigger;
        await jobService.DeleteJobAsync(job.Id);
        Assert.Equal(JobTriggerResult.Ignored, await handler.HandleAsync(currentTrigger));
        Assert.Empty(await dbContext.JobExecutions.ToListAsync());
    }

    [Fact]
    public async Task Trigger_racing_an_edit_cannot_overwrite_the_new_schedule()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Concurrent", 5));
        var oldTrigger = triggerScheduler.Scheduled.Single().Trigger;
        var options = new DbContextOptionsBuilder<SchedulerDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var staleContext = new SchedulerDbContext(options);
        await staleContext.Jobs.SingleAsync(entity => entity.Id == job.Id);

        timeProvider.UtcNow = Start.AddMinutes(1);
        var updated = await jobService.UpdateJobAsync(job.Id, new JobInput("Concurrent", 20));
        Assert.NotNull(updated);

        var staleSchedulingService = new JobSchedulingService(
            staleContext,
            triggerScheduler,
            timeProvider,
            NullLogger<JobSchedulingService>.Instance);
        var staleHandler = new JobTriggerHandler(staleContext, staleSchedulingService, timeProvider);

        Assert.Equal(JobTriggerResult.Ignored, await staleHandler.HandleAsync(oldTrigger));

        await using var verificationContext = new SchedulerDbContext(options);
        var persisted = await verificationContext.Jobs.SingleAsync(entity => entity.Id == job.Id);
        Assert.Equal(2, persisted.ScheduleVersion);
        Assert.Equal(updated.NextRunAtUtc, persisted.NextRunAtUtc);
        Assert.Equal("test:101", persisted.ScheduledTriggerId);
        Assert.Empty(await verificationContext.JobExecutions.ToListAsync());
    }

    [Fact]
    public async Task Scheduling_failure_after_execution_leaves_next_run_pending_for_recovery()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Recoverable", 5));
        var trigger = triggerScheduler.Scheduled.Single().Trigger;
        triggerScheduler.FailScheduling = true;
        timeProvider.UtcNow = Start.AddMinutes(5);

        Assert.Equal(JobTriggerResult.Executed, await handler.HandleAsync(trigger));
        Assert.Null((await dbContext.Jobs.SingleAsync()).ScheduledTriggerId);

        triggerScheduler.FailScheduling = false;
        Assert.True(await schedulingService.ScheduleJobAsync(job.Id));
        Assert.NotNull((await dbContext.Jobs.SingleAsync()).ScheduledTriggerId);
    }

    [Fact]
    public async Task Execution_history_is_newest_first_and_survives_job_deletion()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Historical", 1));
        var firstTrigger = triggerScheduler.Scheduled.Single().Trigger;
        timeProvider.UtcNow = Start.AddMinutes(2);
        await handler.HandleAsync(firstTrigger);

        var secondTrigger = triggerScheduler.Scheduled.Last().Trigger;
        timeProvider.UtcNow = Start.AddMinutes(4);
        await handler.HandleAsync(secondTrigger);
        await jobService.DeleteJobAsync(job.Id);

        var history = await jobService.ListExecutionsAsync();
        Assert.Equal(2, history.Items.Count);
        Assert.True(history.Items[0].ExecutedAtUtc > history.Items[1].ExecutedAtUtc);
        Assert.All(history.Items, execution =>
        {
            Assert.Equal("Historical", execution.JobName);
            Assert.True(execution.IsJobDeleted);
        });
    }

    [Fact]
    public async Task Execution_history_is_returned_in_bounded_pages()
    {
        await InitializeAsync();
        await jobService.CreateJobAsync(new JobInput("Paged history", 1));

        for (var minute = 1; minute <= 3; minute++)
        {
            var trigger = triggerScheduler.Scheduled.Last().Trigger;
            timeProvider.UtcNow = Start.AddMinutes(minute);
            await handler.HandleAsync(trigger);
        }

        var firstPage = await jobService.ListExecutionsAsync(page: 1, pageSize: 2);
        var secondPage = await jobService.ListExecutionsAsync(page: 2, pageSize: 2);

        Assert.Equal(2, firstPage.Items.Count);
        Assert.True(firstPage.HasNextPage);
        Assert.False(firstPage.HasPreviousPage);
        Assert.Single(secondPage.Items);
        Assert.True(secondPage.HasPreviousPage);
        Assert.False(secondPage.HasNextPage);
        Assert.True(firstPage.Items[0].ExecutedAtUtc > firstPage.Items[1].ExecutedAtUtc);
        Assert.True(firstPage.Items[1].ExecutedAtUtc > secondPage.Items[0].ExecutedAtUtc);
    }

    [Fact]
    public async Task Recovery_after_database_reload_preserves_utc_trigger_timestamp()
    {
        await InitializeAsync();
        var job = await jobService.CreateJobAsync(new JobInput("Restart safe", 5));
        triggerScheduler.Scheduled.Clear();

        await dbContext.DisposeAsync();
        dbContext = new SchedulerDbContext(
            new DbContextOptionsBuilder<SchedulerDbContext>().UseSqlite(connection).Options);
        schedulingService = new JobSchedulingService(
            dbContext,
            triggerScheduler,
            timeProvider,
            NullLogger<JobSchedulingService>.Instance);
        handler = new JobTriggerHandler(dbContext, schedulingService, timeProvider);

        var reloaded = await dbContext.Jobs.SingleAsync(entity => entity.Id == job.Id);
        Assert.Equal(DateTimeKind.Utc, reloaded.NextRunAtUtc.Kind);

        Assert.True(await schedulingService.ScheduleJobAsync(job.Id, force: true));
        var trigger = Assert.Single(triggerScheduler.Scheduled).Trigger;
        Assert.Equal("test:101", (await dbContext.Jobs.SingleAsync()).ScheduledTriggerId);
        Assert.Equal(DateTimeKind.Utc, trigger.ScheduledForUtc.Kind);

        var roundTripped = BinaryData.FromObjectAsJson(trigger).ToObjectFromJson<JobTrigger>();
        Assert.NotNull(roundTripped);
        Assert.Equal(DateTimeKind.Utc, roundTripped.ScheduledForUtc.Kind);

        timeProvider.UtcNow = Start.AddMinutes(5);
        Assert.Equal(JobTriggerResult.Executed, await handler.HandleAsync(roundTripped));
        Assert.Single(await dbContext.JobExecutions.ToListAsync());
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
