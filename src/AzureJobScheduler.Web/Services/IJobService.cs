using AzureJobScheduler.Web.Contracts;

namespace AzureJobScheduler.Web.Services;

public interface IJobService
{
    Task<IReadOnlyList<JobDto>> ListJobsAsync(CancellationToken cancellationToken = default);
    Task<JobDto?> GetJobAsync(Guid id, CancellationToken cancellationToken = default);
    Task<JobDto> CreateJobAsync(JobInput input, CancellationToken cancellationToken = default);
    Task<JobDto?> UpdateJobAsync(Guid id, JobInput input, CancellationToken cancellationToken = default);
    Task<bool> DeleteJobAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<JobExecutionDto>> ListExecutionsAsync(CancellationToken cancellationToken = default);
}
