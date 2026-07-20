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
                return Conflict(exception);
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
                return Conflict(exception);
            }
        });

        api.MapDelete("/jobs/{id:guid}", async (Guid id, IJobService jobs, CancellationToken cancellationToken) =>
            await jobs.DeleteJobAsync(id, cancellationToken) ? Results.NoContent() : Results.NotFound());

        api.MapGet("/job-executions", async (IJobService jobs, CancellationToken cancellationToken) =>
            Results.Ok(await jobs.ListExecutionsAsync(cancellationToken)));

        return endpoints;
    }

    private static IResult Conflict(DuplicateJobNameException exception) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "Duplicate job name",
        detail: exception.Message,
        type: "https://httpstatuses.com/409");
}
