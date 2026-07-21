using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.PostgreSql;

namespace AzureJobScheduler.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PostgreSqlTestGroup : ICollectionFixture<PostgreSqlFixture>
{
    public const string Name = "PostgreSQL";
}

public sealed class PostgreSqlFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder(
        "postgres@sha256:3a82e1f56c8f0f5616a11103ac3d47e632c3938698946a7ad26da0df1334744a")
        .WithDatabase("scheduler_tests")
        .WithUsername("scheduler")
        .WithPassword("scheduler-tests")
        .Build();

    public async Task InitializeAsync()
    {
        await container.StartAsync();
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();
    }

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    public SchedulerDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<SchedulerDbContext>()
            .UseNpgsql(container.GetConnectionString(), options => options.SetPostgresVersion(18, 0))
            .Options);
}

[Collection(PostgreSqlTestGroup.Name)]
public sealed class PostgreSqlIntegrationTests(PostgreSqlFixture fixture)
{
    private static readonly DateTimeOffset Start =
        new(2026, 7, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Migrations_and_microsecond_scheduling_work_on_PostgreSQL_18()
    {
        await using var dbContext = fixture.CreateDbContext();
        var timeProvider = new TestTimeProvider(Start.AddTicks(7));
        var scheduler = new TestJobTriggerScheduler();
        var schedulingService = new JobSchedulingService(
            dbContext,
            scheduler,
            timeProvider,
            NullLogger<JobSchedulingService>.Instance);
        var service = new JobService(dbContext, timeProvider, schedulingService);

        var created = await service.CreateJobAsync(
            new JobInput($"PostgreSQL precision {Guid.NewGuid():N}", 5));

        dbContext.ChangeTracker.Clear();
        var persisted = await dbContext.Jobs.SingleAsync(job => job.Id == created.Id);
        Assert.False(created.IsSchedulingPending);
        Assert.NotNull(persisted.ScheduledTriggerId);
        Assert.Equal(0, persisted.NextRunAtUtc.Ticks % 10);
        Assert.Equal(DateTimeKind.Utc, persisted.NextRunAtUtc.Kind);
        Assert.True(persisted.ConcurrencyVersion >= 2);
    }

    [Fact]
    public async Task PostgreSQL_concurrency_token_rejects_a_trigger_racing_an_edit()
    {
        await using var currentContext = fixture.CreateDbContext();
        var timeProvider = new TestTimeProvider(Start);
        var scheduler = new TestJobTriggerScheduler();
        var currentSchedulingService = new JobSchedulingService(
            currentContext,
            scheduler,
            timeProvider,
            NullLogger<JobSchedulingService>.Instance);
        var jobService = new JobService(currentContext, timeProvider, currentSchedulingService);
        var created = await jobService.CreateJobAsync(
            new JobInput($"PostgreSQL race {Guid.NewGuid():N}", 5));
        var oldTrigger = scheduler.Scheduled.Single().Trigger;

        await using var staleContext = fixture.CreateDbContext();
        await staleContext.Jobs.SingleAsync(job => job.Id == created.Id);

        timeProvider.UtcNow = Start.AddMinutes(1);
        var updated = await jobService.UpdateJobAsync(created.Id, new JobInput(created.Name, 20));
        Assert.NotNull(updated);

        var staleSchedulingService = new JobSchedulingService(
            staleContext,
            scheduler,
            timeProvider,
            NullLogger<JobSchedulingService>.Instance);
        var handler = new JobTriggerHandler(staleContext, staleSchedulingService, timeProvider);
        Assert.Equal(JobTriggerResult.Ignored, await handler.HandleAsync(oldTrigger));

        await using var verificationContext = fixture.CreateDbContext();
        var persisted = await verificationContext.Jobs.SingleAsync(job => job.Id == created.Id);
        Assert.Equal(updated.NextRunAtUtc, persisted.NextRunAtUtc);
        Assert.Equal(2, persisted.ScheduleVersion);
        Assert.Empty(await verificationContext.JobExecutions
            .Where(execution => execution.JobId == created.Id)
            .ToListAsync());
    }
}
