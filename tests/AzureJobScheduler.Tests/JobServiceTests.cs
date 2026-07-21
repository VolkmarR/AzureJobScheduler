using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AzureJobScheduler.Tests;

public sealed class JobServiceTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 7, 21, 8, 0, 0, TimeSpan.Zero);
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private SchedulerDbContext dbContext = null!;
    private JobService service = null!;
    private TestTimeProvider timeProvider = null!;
    private TestJobTriggerScheduler triggerScheduler = null!;

    private async Task InitializeAsync()
    {
        await connection.OpenAsync();
        dbContext = new SchedulerDbContext(
            new DbContextOptionsBuilder<SchedulerDbContext>().UseSqlite(connection).Options);
        await dbContext.Database.EnsureCreatedAsync();
        timeProvider = new TestTimeProvider(Now);
        triggerScheduler = new TestJobTriggerScheduler();
        var schedulingService = new JobSchedulingService(
            dbContext,
            triggerScheduler,
            timeProvider,
            NullLogger<JobSchedulingService>.Instance);
        service = new JobService(dbContext, timeProvider, schedulingService);
    }

    [Fact]
    public async Task Create_trims_normalizes_and_sets_first_run()
    {
        await InitializeAsync();

        var created = await service.CreateJobAsync(new JobInput("  Daily cleanup  ", 15));
        var entity = await dbContext.Jobs.SingleAsync();

        Assert.Equal("Daily cleanup", created.Name);
        Assert.Equal("DAILY CLEANUP", entity.NormalizedName);
        Assert.Equal(Now.UtcDateTime.AddMinutes(15), created.NextRunAtUtc);
        Assert.False(created.IsSchedulingPending);
        Assert.Equal(1, entity.ScheduleVersion);
        var scheduled = Assert.Single(triggerScheduler.Scheduled);
        Assert.Equal(created.NextRunAtUtc, scheduled.EnqueueAtUtc);
    }

    [Fact]
    public async Task Generated_timestamps_use_PostgreSQL_microsecond_precision()
    {
        await InitializeAsync();
        timeProvider.UtcNow = Now.AddTicks(7);

        var created = await service.CreateJobAsync(new JobInput("Precise", 15));
        var entity = await dbContext.Jobs.SingleAsync();
        var scheduled = Assert.Single(triggerScheduler.Scheduled);

        Assert.Equal(0, created.NextRunAtUtc.Ticks % 10);
        Assert.Equal(0, entity.CreatedAtUtc.Ticks % 10);
        Assert.Equal(0, entity.UpdatedAtUtc.Ticks % 10);
        Assert.Equal(created.NextRunAtUtc, scheduled.Trigger.ScheduledForUtc);
        Assert.False(created.IsSchedulingPending);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("job", 0)]
    [InlineData("job", -1)]
    [InlineData("job", 525601)]
    public async Task Create_rejects_invalid_input(string? name, int interval)
    {
        await InitializeAsync();
        await Assert.ThrowsAsync<JobValidationException>(() =>
            service.CreateJobAsync(new JobInput(name, interval)));
    }

    [Fact]
    public async Task Active_names_are_unique_but_deleted_names_can_be_reused()
    {
        await InitializeAsync();
        var first = await service.CreateJobAsync(new JobInput("Cleanup", 5));

        await Assert.ThrowsAsync<DuplicateJobNameException>(() =>
            service.CreateJobAsync(new JobInput("cleanup", 10)));

        Assert.True(await service.DeleteJobAsync(first.Id));
        var replacement = await service.CreateJobAsync(new JobInput("CLEANUP", 10));
        Assert.NotEqual(first.Id, replacement.Id);
    }

    [Fact]
    public async Task Update_increments_version_and_restarts_interval()
    {
        await InitializeAsync();
        var created = await service.CreateJobAsync(new JobInput("Cleanup", 5));
        timeProvider.UtcNow = Now.AddHours(1);

        var updated = await service.UpdateJobAsync(created.Id, new JobInput("Cleanup files", 20));
        var entity = await dbContext.Jobs.SingleAsync(job => job.Id == created.Id);

        Assert.NotNull(updated);
        Assert.Equal(2, entity.ScheduleVersion);
        Assert.Equal(timeProvider.UtcNow.UtcDateTime.AddMinutes(20), updated.NextRunAtUtc);
        Assert.Single(triggerScheduler.Cancelled);
        Assert.Equal(2, triggerScheduler.Scheduled.Count);
    }

    [Fact]
    public async Task Broker_failure_keeps_created_job_pending()
    {
        await InitializeAsync();
        triggerScheduler.FailScheduling = true;

        var created = await service.CreateJobAsync(new JobInput("Pending job", 5));

        Assert.True(created.IsSchedulingPending);
        Assert.Null((await dbContext.Jobs.SingleAsync()).ScheduledTriggerId);
    }

    [Fact]
    public async Task Trigger_that_executes_immediately_does_not_overwrite_the_next_handle()
    {
        await InitializeAsync();
        triggerScheduler.BeforeReturn = async (trigger, _, cancellationToken) =>
        {
            await using var concurrentContext = new SchedulerDbContext(
                new DbContextOptionsBuilder<SchedulerDbContext>().UseSqlite(connection).Options);
            var concurrentJob = await concurrentContext.Jobs.SingleAsync(
                job => job.Id == trigger.JobId,
                cancellationToken);
            concurrentJob.NextRunAtUtc = trigger.ScheduledForUtc.AddMinutes(5);
            concurrentJob.ScheduledTriggerId = "test:next";
            await concurrentContext.SaveChangesAsync(cancellationToken);
        };

        var created = await service.CreateJobAsync(new JobInput("Immediate", 5));

        Assert.Equal("test:next", (await dbContext.Jobs.SingleAsync()).ScheduledTriggerId);
        Assert.Equal("test:100", Assert.Single(triggerScheduler.Cancelled));
        Assert.False(created.IsSchedulingPending);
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
