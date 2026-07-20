using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Models;
using AzureJobScheduler.Web.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace AzureJobScheduler.Web.Services;

public sealed class JobService(
    SchedulerDbContext dbContext,
    TimeProvider timeProvider,
    IJobSchedulingService schedulingService) : IJobService
{
    public async Task<IReadOnlyList<JobDto>> ListJobsAsync(CancellationToken cancellationToken = default) =>
        await dbContext.Jobs
            .AsNoTracking()
            .Where(job => !job.IsDeleted)
            .OrderBy(job => job.Name)
            .Select(job => ToDto(job))
            .ToListAsync(cancellationToken);

    public async Task<JobDto?> GetJobAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var job = await dbContext.Jobs.AsNoTracking()
            .SingleOrDefaultAsync(job => job.Id == id && !job.IsDeleted, cancellationToken);
        return job is null ? null : ToDto(job);
    }

    public async Task<JobDto> CreateJobAsync(JobInput input, CancellationToken cancellationToken = default)
    {
        var (name, normalizedName) = Validate(input);
        await EnsureUniqueNameAsync(normalizedName, null, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var job = new Job
        {
            Id = Guid.NewGuid(),
            Name = name,
            NormalizedName = normalizedName,
            IntervalMinutes = input.IntervalMinutes,
            ScheduleVersion = 1,
            NextRunAtUtc = now.AddMinutes(input.IntervalMinutes),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Jobs.Add(job);
        await SaveAsync(name, cancellationToken);
        await schedulingService.ScheduleJobAsync(job.Id, cancellationToken: cancellationToken);
        return ToDto(job);
    }

    public async Task<JobDto?> UpdateJobAsync(Guid id, JobInput input, CancellationToken cancellationToken = default)
    {
        var (name, normalizedName) = Validate(input);
        var job = await dbContext.Jobs.SingleOrDefaultAsync(
            job => job.Id == id && !job.IsDeleted,
            cancellationToken);
        if (job is null)
        {
            return null;
        }

        await EnsureUniqueNameAsync(normalizedName, id, cancellationToken);
        var oldSequenceNumber = job.ScheduledMessageSequenceNumber;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        job.Name = name;
        job.NormalizedName = normalizedName;
        job.IntervalMinutes = input.IntervalMinutes;
        job.ScheduleVersion++;
        job.NextRunAtUtc = now.AddMinutes(input.IntervalMinutes);
        job.ScheduledMessageSequenceNumber = null;
        job.UpdatedAtUtc = now;

        await SaveAsync(name, cancellationToken);
        await schedulingService.CancelScheduledMessageAsync(oldSequenceNumber, cancellationToken);
        await schedulingService.ScheduleJobAsync(job.Id, cancellationToken: cancellationToken);
        return ToDto(job);
    }

    public async Task<bool> DeleteJobAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var job = await dbContext.Jobs.SingleOrDefaultAsync(
            job => job.Id == id && !job.IsDeleted,
            cancellationToken);
        if (job is null)
        {
            return false;
        }

        var oldSequenceNumber = job.ScheduledMessageSequenceNumber;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        job.IsDeleted = true;
        job.ScheduleVersion++;
        job.ScheduledMessageSequenceNumber = null;
        job.UpdatedAtUtc = now;
        job.DeletedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        await schedulingService.CancelScheduledMessageAsync(oldSequenceNumber, cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<JobExecutionDto>> ListExecutionsAsync(CancellationToken cancellationToken = default) =>
        await dbContext.JobExecutions
            .AsNoTracking()
            .OrderByDescending(execution => execution.ExecutedAtUtc)
            .Select(execution => new JobExecutionDto(
                execution.Id,
                execution.JobId,
                execution.Job.Name,
                execution.Job.IsDeleted,
                execution.ScheduledForUtc,
                execution.ExecutedAtUtc,
                execution.ExecutedAtUtc - execution.ScheduledForUtc))
            .ToListAsync(cancellationToken);

    private static (string Name, string NormalizedName) Validate(JobInput input)
    {
        var errors = new Dictionary<string, string[]>();
        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            errors["name"] = ["Name is required."];
        }
        else if (name.Length > 100)
        {
            errors["name"] = ["Name must not exceed 100 characters."];
        }

        if (input.IntervalMinutes is < 1 or > 525_600)
        {
            errors["intervalMinutes"] = ["Interval must be between 1 and 525600 minutes."];
        }

        if (errors.Count > 0)
        {
            throw new JobValidationException(errors);
        }

        return (name, name.ToUpperInvariant());
    }

    private async Task EnsureUniqueNameAsync(string normalizedName, Guid? excludedId, CancellationToken cancellationToken)
    {
        if (await dbContext.Jobs.AnyAsync(
                job => !job.IsDeleted && job.NormalizedName == normalizedName && job.Id != excludedId,
                cancellationToken))
        {
            throw new DuplicateJobNameException(normalizedName);
        }
    }

    private async Task SaveAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true)
        {
            throw new DuplicateJobNameException(name);
        }
    }

    private static JobDto ToDto(Job job) => new(
        job.Id,
        job.Name,
        job.IntervalMinutes,
        job.NextRunAtUtc,
        job.ScheduledMessageSequenceNumber is null);
}
