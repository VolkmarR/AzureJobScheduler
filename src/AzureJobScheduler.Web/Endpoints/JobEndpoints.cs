using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Services;

namespace AzureJobScheduler.Web.Endpoints;

public static class JobEndpoints
{
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api");

        api.MapGet("/jobs", async (IJobService jobs, CancellationToken cancellationToken) =>
            Results.Ok(await jobs.ListJobsAsync(cancellationToken)));

        api.MapGet("/jobs/{id:guid}", async (Guid id, IJobService jobs, CancellationToken cancellationToken) =>
        {
            var job = await jobs.GetJobAsync(id, cancellationToken);
            return job is null ? Results.NotFound() : Results.Ok(job);
        });

        api.MapPost("/jobs", async (JobInput input, IJobService jobs, CancellationToken cancellationToken) =>
        {
            try
            {
                var job = await jobs.CreateJobAsync(input, cancellationToken);
                return Results.Created($"/api/jobs/{job.Id}", job);
            }
            catch (JobValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (DuplicateJobNameException exception)
            {
                return Conflict("Duplicate job name", exception.Message);
            }
            catch (JobConcurrencyException exception)
            {
                return Conflict("Job changed", exception.Message);
            }
        });

        api.MapPut("/jobs/{id:guid}", async (Guid id, JobInput input, IJobService jobs, CancellationToken cancellationToken) =>
        {
            try
            {
                var job = await jobs.UpdateJobAsync(id, input, cancellationToken);
                return job is null ? Results.NotFound() : Results.Ok(job);
            }
            catch (JobValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
            catch (DuplicateJobNameException exception)
            {
                return Conflict("Duplicate job name", exception.Message);
            }
            catch (JobConcurrencyException exception)
            {
                return Conflict("Job changed", exception.Message);
            }
        });

        api.MapDelete("/jobs/{id:guid}", async (Guid id, IJobService jobs, CancellationToken cancellationToken) =>
        {
            try
            {
                return await jobs.DeleteJobAsync(id, cancellationToken)
                    ? Results.NoContent()
                    : Results.NotFound();
            }
            catch (JobConcurrencyException exception)
            {
                return Conflict("Job changed", exception.Message);
            }
        });

        api.MapGet("/job-executions", async (
            int? page,
            int? pageSize,
            IJobService jobs,
            CancellationToken cancellationToken) =>
        {
            var requestedPage = page ?? 1;
            var requestedPageSize = pageSize ?? ExecutionPaging.DefaultPageSize;
            var errors = ValidateExecutionPage(requestedPage, requestedPageSize);
            return errors.Count > 0
                ? Results.ValidationProblem(errors)
                : Results.Ok(await jobs.ListExecutionsAsync(
                    requestedPage,
                    requestedPageSize,
                    cancellationToken));
        });

        return endpoints;
    }

    private static IResult Conflict(string title, string detail) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: title,
        detail: detail,
        type: "https://httpstatuses.com/409");

    private static Dictionary<string, string[]> ValidateExecutionPage(int page, int pageSize)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1)
        {
            errors["page"] = ["Page must be at least 1."];
        }

        if (pageSize is < 1 or > ExecutionPaging.MaximumPageSize)
        {
            errors["pageSize"] = [$"Page size must be between 1 and {ExecutionPaging.MaximumPageSize}."];
        }

        return errors;
    }
}
