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
        var validatedInput = Validate(input);
        await EnsureUniqueNameAsync(validatedInput.NormalizedName, null, cancellationToken);

        var now = UtcTimestamp.From(timeProvider.GetUtcNow());
        var job = new Job
        {
            Id = Guid.NewGuid(),
            Name = validatedInput.Name,
            NormalizedName = validatedInput.NormalizedName,
            IntervalMinutes = validatedInput.IntervalMinutes,
            ScheduleVersion = 1,
            NextRunAtUtc = now.AddMinutes(validatedInput.IntervalMinutes),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Jobs.Add(job);
        await SaveAsync(validatedInput.Name, cancellationToken);
        await schedulingService.ScheduleJobAsync(job.Id, cancellationToken: cancellationToken);
        return ToDto(job);
    }

    public async Task<JobDto?> UpdateJobAsync(Guid id, JobInput input, CancellationToken cancellationToken = default)
    {
        var validatedInput = Validate(input);
        var job = await dbContext.Jobs.SingleOrDefaultAsync(
            job => job.Id == id && !job.IsDeleted,
            cancellationToken);
        if (job is null)
        {
            return null;
        }

        await EnsureUniqueNameAsync(validatedInput.NormalizedName, id, cancellationToken);
        var oldTriggerId = job.ScheduledTriggerId;
        var now = UtcTimestamp.From(timeProvider.GetUtcNow());
        job.Name = validatedInput.Name;
        job.NormalizedName = validatedInput.NormalizedName;
        job.IntervalMinutes = validatedInput.IntervalMinutes;
        job.ScheduleVersion++;
        job.NextRunAtUtc = now.AddMinutes(validatedInput.IntervalMinutes);
        job.ScheduledTriggerId = null;
        job.UpdatedAtUtc = now;

        await SaveAsync(validatedInput.Name, cancellationToken);
        await schedulingService.CancelScheduledTriggerAsync(oldTriggerId, cancellationToken);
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

        var oldTriggerId = job.ScheduledTriggerId;
        var now = UtcTimestamp.From(timeProvider.GetUtcNow());
        job.IsDeleted = true;
        job.ScheduleVersion++;
        job.ScheduledTriggerId = null;
        job.UpdatedAtUtc = now;
        job.DeletedAtUtc = now;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new JobConcurrencyException(id, exception);
        }
        await schedulingService.CancelScheduledTriggerAsync(oldTriggerId, cancellationToken);
        return true;
    }

    public async Task<JobExecutionPage> ListExecutionsAsync(
        int page = 1,
        int pageSize = ExecutionPaging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, ExecutionPaging.MaximumPageSize);

        var skip = checked((page - 1) * pageSize);
        var items = await dbContext.JobExecutions
            .AsNoTracking()
            .OrderByDescending(execution => execution.ExecutedAtUtc)
            .ThenByDescending(execution => execution.Id)
            .Skip(skip)
            .Take(pageSize + 1)
            .Select(execution => new JobExecutionDto(
                execution.Id,
                execution.JobId,
                execution.Job.Name,
                execution.Job.IsDeleted,
                execution.ScheduledForUtc,
                execution.ExecutedAtUtc,
                execution.ExecutedAtUtc - execution.ScheduledForUtc))
            .ToListAsync(cancellationToken);

        var hasNextPage = items.Count > pageSize;
        if (hasNextPage)
        {
            items.RemoveAt(items.Count - 1);
        }

        return new JobExecutionPage(items, page, pageSize, page > 1, hasNextPage);
    }

    private static ValidatedJobInput Validate(JobInput input)
    {
        var errors = new Dictionary<string, string[]>();
        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            errors["name"] = ["Name is required."];
        }
        else if (name.Length > JobConstraints.MaximumNameLength)
        {
            errors["name"] = ["Name must not exceed 100 characters."];
        }

        if (input.IntervalMinutes is
            < JobConstraints.MinimumIntervalMinutes or
            > JobConstraints.MaximumIntervalMinutes)
        {
            errors["intervalMinutes"] = ["Interval must be between 1 and 525600 minutes."];
        }

        if (errors.Count > 0)
        {
            throw new JobValidationException(errors);
        }

        return new ValidatedJobInput(name, name.ToUpperInvariant(), input.IntervalMinutes);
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
        catch (DbUpdateConcurrencyException exception)
        {
            throw new JobConcurrencyException(exception);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueConstraintViolation(SchedulerDbContext.ActiveJobNameIndex))
        {
            throw new DuplicateJobNameException(name);
        }
    }

    private static JobDto ToDto(Job job) => new(
        job.Id,
        job.Name,
        job.IntervalMinutes,
        job.NextRunAtUtc,
        job.ScheduledTriggerId is null);

    private sealed record ValidatedJobInput(
        string Name,
        string NormalizedName,
        int IntervalMinutes);
}
