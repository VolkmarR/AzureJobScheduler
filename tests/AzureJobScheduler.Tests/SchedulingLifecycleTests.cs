using Azure.Messaging.ServiceBus;
using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Scheduling.AzureServiceBus;
using AzureJobScheduler.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AzureJobScheduler.Tests;

public sealed class SchedulingLifecycleTests
{
    [Fact]
    public async Task Startup_preserves_a_durable_provider_handle()
    {
        await using var fixture = await RecoveryFixture.CreateAsync(requiresStartupRescheduling: false);
        var job = await fixture.CreateJobAsync();
        var originalHandle = await fixture.GetHandleAsync(job.Id);

        await fixture.RecoverAtStartupAsync();

        Assert.Single(fixture.Scheduler.Scheduled);
        Assert.Empty(fixture.Scheduler.Cancelled);
        Assert.Equal(originalHandle, await fixture.GetHandleAsync(job.Id));
    }

    [Fact]
    public async Task Startup_rebuilds_an_in_memory_provider_handle()
    {
        await using var fixture = await RecoveryFixture.CreateAsync(requiresStartupRescheduling: true);
        var job = await fixture.CreateJobAsync();
        var originalHandle = await fixture.GetHandleAsync(job.Id);

        await fixture.RecoverAtStartupAsync();

        Assert.Equal(2, fixture.Scheduler.Scheduled.Count);
        Assert.Equal(originalHandle, Assert.Single(fixture.Scheduler.Cancelled));
        Assert.NotEqual(originalHandle, await fixture.GetHandleAsync(job.Id));
    }

    [Fact]
    public async Task Startup_replaces_a_foreign_provider_handle()
    {
        await using var fixture = await RecoveryFixture.CreateAsync(requiresStartupRescheduling: false);
        var job = await fixture.CreateJobAsync();
        await fixture.SetHandleAsync(job.Id, "foreign:42");
        fixture.Scheduler.Scheduled.Clear();
        fixture.Scheduler.Cancelled.Clear();

        await fixture.RecoverAtStartupAsync();

        Assert.Single(fixture.Scheduler.Scheduled);
        Assert.Equal("foreign:42", Assert.Single(fixture.Scheduler.Cancelled));
        Assert.StartsWith("test:", await fixture.GetHandleAsync(job.Id));
    }

    [Fact]
    public async Task Service_Bus_processor_startup_failure_escapes_the_background_service()
    {
        var processor = new FailingAzureServiceBusProcessor();
        var services = new ServiceCollection().BuildServiceProvider();
        using var worker = new AzureServiceBusJobProcessor(
            new FailingAzureServiceBusProcessorFactory(processor),
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AzureServiceBusJobProcessor>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await worker.ExecuteTask!);
        Assert.True(processor.Disposed);
        Assert.False(processor.Stopped);
    }

    [Fact]
    public async Task Service_Bus_processor_delivers_and_completes_a_valid_trigger()
    {
        await using var fixture = await RecoveryFixture.CreateAsync(requiresStartupRescheduling: false);
        var job = await fixture.CreateJobAsync();
        var context = new TestAzureServiceBusMessageContext(
            Assert.Single(fixture.Scheduler.Scheduled).Trigger);
        var processor = new AzureServiceBusJobProcessor(
            new FailingAzureServiceBusProcessorFactory(new FailingAzureServiceBusProcessor()),
            fixture.ScopeFactory,
            NullLogger<AzureServiceBusJobProcessor>.Instance);

        await processor.ProcessMessageAsync(context);

        Assert.True(context.Completed);
        Assert.False(context.Abandoned);
        Assert.False(context.DeadLettered);
        Assert.Equal(1, await fixture.GetExecutionCountAsync(job.Id));
    }

    [Fact]
    public async Task Service_Bus_processor_dead_letters_a_malformed_trigger()
    {
        await using var fixture = await RecoveryFixture.CreateAsync(requiresStartupRescheduling: false);
        var context = new TestAzureServiceBusMessageContext(trigger: null);
        var processor = new AzureServiceBusJobProcessor(
            new FailingAzureServiceBusProcessorFactory(new FailingAzureServiceBusProcessor()),
            fixture.ScopeFactory,
            NullLogger<AzureServiceBusJobProcessor>.Instance);

        await processor.ProcessMessageAsync(context);

        Assert.False(context.Completed);
        Assert.False(context.Abandoned);
        Assert.True(context.DeadLettered);
        Assert.Equal("InvalidJobTrigger", context.DeadLetterReason);
    }

    private sealed class RecoveryFixture : IAsyncDisposable
    {
        private static readonly DateTimeOffset Now =
            new(2026, 7, 21, 8, 0, 0, TimeSpan.Zero);
        private readonly SqliteConnection connection;
        private readonly ServiceProvider services;

        private RecoveryFixture(
            SqliteConnection connection,
            ServiceProvider services,
            TestJobTriggerScheduler scheduler)
        {
            this.connection = connection;
            this.services = services;
            Scheduler = scheduler;
        }

        public TestJobTriggerScheduler Scheduler { get; }
        public IServiceScopeFactory ScopeFactory =>
            services.GetRequiredService<IServiceScopeFactory>();

        public static async Task<RecoveryFixture> CreateAsync(bool requiresStartupRescheduling)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var scheduler = new TestJobTriggerScheduler
            {
                RequiresStartupRescheduling = requiresStartupRescheduling
            };
            var serviceCollection = new ServiceCollection();
            serviceCollection.AddLogging();
            serviceCollection.AddSingleton<TimeProvider>(new TestTimeProvider(Now));
            serviceCollection.AddSingleton<IJobTriggerScheduler>(scheduler);
            serviceCollection.AddDbContext<SchedulerDbContext>(options => options.UseSqlite(connection));
            serviceCollection.AddScoped<IJobSchedulingService, JobSchedulingService>();
            serviceCollection.AddScoped<IJobService, JobService>();
            serviceCollection.AddScoped<JobTriggerHandler>();
            var services = serviceCollection.BuildServiceProvider();

            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SchedulerDbContext>()
                .Database.EnsureCreatedAsync();
            return new RecoveryFixture(connection, services, scheduler);
        }

        public async Task<JobDto> CreateJobAsync()
        {
            await using var scope = services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IJobService>()
                .CreateJobAsync(new JobInput($"Recovery {Guid.NewGuid():N}", 5));
        }

        public async Task RecoverAtStartupAsync()
        {
            var recovery = new JobScheduleRecoveryService(
                services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<JobScheduleRecoveryService>.Instance);
            await recovery.RecoverAsync(isStartup: true, CancellationToken.None);
        }

        public async Task<string?> GetHandleAsync(Guid jobId)
        {
            await using var scope = services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<SchedulerDbContext>()
                .Jobs.Where(job => job.Id == jobId)
                .Select(job => job.ScheduledTriggerId)
                .SingleAsync();
        }

        public async Task SetHandleAsync(Guid jobId, string triggerId)
        {
            await using var scope = services.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
            var job = await dbContext.Jobs.SingleAsync(job => job.Id == jobId);
            job.ScheduledTriggerId = triggerId;
            await dbContext.SaveChangesAsync();
        }

        public async Task<int> GetExecutionCountAsync(Guid jobId)
        {
            await using var scope = services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<SchedulerDbContext>()
                .JobExecutions.CountAsync(execution => execution.JobId == jobId);
        }

        public async ValueTask DisposeAsync()
        {
            await services.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class FailingAzureServiceBusProcessorFactory(
        FailingAzureServiceBusProcessor processor) : IAzureServiceBusProcessorFactory
    {
        public IAzureServiceBusProcessor Create() => processor;
    }

    private sealed class FailingAzureServiceBusProcessor : IAzureServiceBusProcessor
    {
        public bool Disposed { get; private set; }
        public bool Stopped { get; private set; }

        public event Func<ProcessMessageEventArgs, Task> ProcessMessageAsync
        {
            add { }
            remove { }
        }

        public event Func<ProcessErrorEventArgs, Task> ProcessErrorAsync
        {
            add { }
            remove { }
        }

        public Task StartProcessingAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated processor startup failure.");

        public Task StopProcessingAsync(CancellationToken cancellationToken)
        {
            Stopped = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestAzureServiceBusMessageContext(
        JobTrigger? trigger) : IAzureServiceBusMessageContext
    {
        public string MessageId { get; } = Guid.NewGuid().ToString("N");
        public CancellationToken CancellationToken => CancellationToken.None;
        public bool Completed { get; private set; }
        public bool Abandoned { get; private set; }
        public bool DeadLettered { get; private set; }
        public string? DeadLetterReason { get; private set; }

        public JobTrigger? DeserializeTrigger() => trigger;

        public Task CompleteAsync()
        {
            Completed = true;
            return Task.CompletedTask;
        }

        public Task AbandonAsync()
        {
            Abandoned = true;
            return Task.CompletedTask;
        }

        public Task DeadLetterAsync(string reason, string description)
        {
            DeadLettered = true;
            DeadLetterReason = reason;
            return Task.CompletedTask;
        }
    }
}
