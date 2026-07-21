using AzureJobScheduler.Web.Contracts;

namespace AzureJobScheduler.Web.Services;

public interface IJobService
{
    Task<IReadOnlyList<JobDto>> ListJobsAsync(CancellationToken cancellationToken = default);
    Task<JobDto?> GetJobAsync(Guid id, CancellationToken cancellationToken = default);
    Task<JobDto> CreateJobAsync(JobInput input, CancellationToken cancellationToken = default);
    Task<JobDto?> UpdateJobAsync(Guid id, JobInput input, CancellationToken cancellationToken = default);
    Task<bool> DeleteJobAsync(Guid id, CancellationToken cancellationToken = default);
    Task<JobExecutionPage> ListExecutionsAsync(
        int page = 1,
        int pageSize = ExecutionPaging.DefaultPageSize,
        CancellationToken cancellationToken = default);
}
