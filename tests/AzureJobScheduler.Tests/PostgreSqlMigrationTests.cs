using AzureJobScheduler.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AzureJobScheduler.Tests;

public sealed class PostgreSqlMigrationTests
{
    [Fact]
    public void Initial_migration_uses_PostgreSQL_types_and_filter_syntax()
    {
        var options = new DbContextOptionsBuilder<SchedulerDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;
        using var dbContext = new SchedulerDbContext(options);

        var script = dbContext.GetService<IMigrator>().GenerateScript();

        Assert.Contains("uuid", script);
        Assert.Contains("timestamp with time zone", script);
        Assert.Contains("ConcurrencyVersion", script);
        Assert.Contains(SchedulerDbContext.JobExecutionHistoryIndex, script);
        Assert.Contains("WHERE \"IsDeleted\" = FALSE", script);
        Assert.DoesNotContain("ScheduledMessageSequenceNumber", script);
    }
}
