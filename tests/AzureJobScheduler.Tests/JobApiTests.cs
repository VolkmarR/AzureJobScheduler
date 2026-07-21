using System.Net;
using System.Net.Http.Json;
using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AzureJobScheduler.Tests;

public sealed class JobApiTests : IClassFixture<JobApiFactory>
{
    private readonly HttpClient client;
    private readonly JobApiFactory factory;

    public JobApiTests(JobApiFactory factory)
    {
        this.factory = factory;
        client = factory.CreateClient();
    }

    [Fact]
    public async Task Crud_endpoints_return_expected_status_codes()
    {
        var createResponse = await client.PostAsJsonAsync("/api/jobs", new JobInput("API job", 10));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<JobDto>();
        Assert.NotNull(created);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
            var entity = await dbContext.Jobs.FindAsync(created.Id);
            Assert.StartsWith("tickerq:", entity?.ScheduledTriggerId);
        }

        var getResponse = await client.GetAsync($"/api/jobs/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var updateResponse = await client.PutAsJsonAsync(
            $"/api/jobs/{created.Id}",
            new JobInput("Updated API job", 20));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var deleteResponse = await client.DeleteAsync($"/api/jobs/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jobs/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task Invalid_input_and_duplicate_name_return_problem_details()
    {
        var invalid = await client.PostAsJsonAsync("/api/jobs", new JobInput("", 0));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);

        var uniqueName = $"duplicate-{Guid.NewGuid():N}";
        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync("/api/jobs", new JobInput(uniqueName, 5))).StatusCode);
        var duplicate = await client.PostAsJsonAsync("/api/jobs", new JobInput(uniqueName.ToUpperInvariant(), 5));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("application/problem+json", duplicate.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Execution_history_endpoint_is_paginated_and_validated()
    {
        var response = await client.GetAsync("/api/job-executions?page=1&pageSize=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<JobExecutionPage>();
        Assert.NotNull(page);
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.PageSize);
        Assert.True(page.Items.Count <= 1);

        var invalid = await client.GetAsync("/api/job-executions?page=0&pageSize=201");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
    }
}

public sealed class JobApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();
        builder.UseEnvironment("Testing");
        builder.UseSetting("Scheduling:Provider", "TickerQ");
        builder.UseSetting("OpenTelemetry:Enabled", "false");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<SchedulerDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<SchedulerDbContext>>();
            services.RemoveAll<SchedulerDbContext>();
            services.AddDbContext<SchedulerDbContext>(options => options.UseSqlite(connection));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            connection.Dispose();
        }
    }
}
