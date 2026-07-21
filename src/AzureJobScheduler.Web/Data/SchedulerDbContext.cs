using AzureJobScheduler.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Data;

public sealed class SchedulerDbContext(DbContextOptions<SchedulerDbContext> options) : DbContext(options)
{
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobExecution> JobExecutions => Set<JobExecution>();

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
            entity.HasIndex(job => job.NormalizedName)
                .IsUnique()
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
            }).IsUnique();
        });
    }
}
