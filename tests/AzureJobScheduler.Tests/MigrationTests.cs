using AzureJobScheduler.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AzureJobScheduler.Tests;

public sealed class MigrationTests
{
    [Fact]
    public async Task Trigger_handle_migration_preserves_jobs_and_execution_history()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = new SchedulerDbContext(
            new DbContextOptionsBuilder<SchedulerDbContext>().UseSqlite(connection).Options);
        var migrator = dbContext.GetService<IMigrator>();
        await migrator.MigrateAsync("20260720220830_InitialCreate");

        var jobId = Guid.NewGuid();
        var executionId = Guid.NewGuid();
        var now = new DateTime(2026, 7, 21, 8, 0, 0, DateTimeKind.Utc);
        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Jobs
                (Id, Name, NormalizedName, IntervalMinutes, ScheduleVersion, NextRunAtUtc,
                 ScheduledMessageSequenceNumber, IsDeleted, CreatedAtUtc, UpdatedAtUtc, DeletedAtUtc)
            VALUES
                ({jobId}, {"Migrated job"}, {"MIGRATED JOB"}, {5}, {1}, {now},
                 {12345L}, {false}, {now}, {now}, {null});
            """);
        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO JobExecutions
                (Id, JobId, ScheduleVersion, ScheduledForUtc, ExecutedAtUtc)
            VALUES
                ({executionId}, {jobId}, {1}, {now}, {now});
            """);

        await migrator.MigrateAsync();
        dbContext.ChangeTracker.Clear();

        var job = await dbContext.Jobs.SingleAsync();
        Assert.Equal("Migrated job", job.Name);
        Assert.Equal("12345", job.ScheduledTriggerId);
        Assert.Equal(executionId, (await dbContext.JobExecutions.SingleAsync()).Id);
    }
}
