using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Tests;

public sealed class JobServiceTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 7, 21, 8, 0, 0, TimeSpan.Zero);
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private SchedulerDbContext dbContext = null!;
    private JobService service = null!;
    private TestTimeProvider timeProvider = null!;

    private async Task InitializeAsync()
    {
        await connection.OpenAsync();
        dbContext = new SchedulerDbContext(
            new DbContextOptionsBuilder<SchedulerDbContext>().UseSqlite(connection).Options);
        await dbContext.Database.EnsureCreatedAsync();
        timeProvider = new TestTimeProvider(Now);
        service = new JobService(dbContext, timeProvider);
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
        Assert.True(created.IsSchedulingPending);
        Assert.Equal(1, entity.ScheduleVersion);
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
