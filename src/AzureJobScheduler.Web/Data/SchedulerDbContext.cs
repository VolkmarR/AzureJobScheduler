using AzureJobScheduler.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Data;

public sealed class SchedulerDbContext(DbContextOptions<SchedulerDbContext> options) : DbContext(options)
{
    internal const string ActiveJobNameIndex = "IX_Jobs_NormalizedName";
    internal const string JobExecutionOccurrenceIndex =
        "IX_JobExecutions_JobId_ScheduleVersion_ScheduledForUtc";
    internal const string JobExecutionHistoryIndex = "IX_JobExecutions_ExecutedAtUtc_Id";

    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobExecution> JobExecutions => Set<JobExecution>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampJobConcurrencyVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        StampJobConcurrencyVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Job>(entity =>
        {
            entity.ToTable("Jobs");
            entity.HasKey(job => job.Id);
            entity.Property(job => job.Name).HasMaxLength(100).IsRequired();
            entity.Property(job => job.NormalizedName).HasMaxLength(100).IsRequired();
            entity.Property(job => job.ConcurrencyVersion).IsConcurrencyToken();
            entity.HasIndex(job => job.NormalizedName)
                .IsUnique()
                .HasDatabaseName(ActiveJobNameIndex)
                .HasFilter("\"IsDeleted\" = FALSE");
            entity.HasMany(job => job.Executions)
                .WithOne(execution => execution.Job)
                .HasForeignKey(execution => execution.JobId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<JobExecution>(entity =>
        {
            entity.ToTable("JobExecutions");
            entity.HasKey(execution => execution.Id);
            entity.HasIndex(execution => new
            {
                execution.JobId,
                execution.ScheduleVersion,
                execution.ScheduledForUtc
            }).IsUnique()
              .HasDatabaseName(JobExecutionOccurrenceIndex);
            entity.HasIndex(execution => new { execution.ExecutedAtUtc, execution.Id })
                .IsDescending()
                .HasDatabaseName(JobExecutionHistoryIndex);
        });
    }

    private void StampJobConcurrencyVersions()
    {
        foreach (var entry in ChangeTracker.Entries<Job>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Property(job => job.ConcurrencyVersion).CurrentValue = 1;
                    break;
                case EntityState.Modified:
                    var version = entry.Property(job => job.ConcurrencyVersion);
                    version.CurrentValue = checked(version.OriginalValue + 1);
                    break;
            }
        }
    }
}
