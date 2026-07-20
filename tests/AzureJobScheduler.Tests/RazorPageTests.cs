using System.Net;
using System.Net.Http.Json;
using AzureJobScheduler.Web.Contracts;

namespace AzureJobScheduler.Tests;

public sealed class RazorPageTests(JobApiFactory factory) : IClassFixture<JobApiFactory>
{
    [Fact]
    public async Task Root_redirects_to_jobs_and_management_pages_render()
    {
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        var root = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, root.StatusCode);
        Assert.Equal("/Jobs", root.Headers.Location?.OriginalString);

        var jobsHtml = await (await client.GetAsync("/Jobs")).Content.ReadAsStringAsync();
        Assert.Contains("Background jobs", jobsHtml);
        Assert.Contains("Add job", jobsHtml);

        var createHtml = await (await client.GetAsync("/Jobs/Create")).Content.ReadAsStringAsync();
        Assert.Contains("Add background job", createHtml);
        Assert.Contains("data-val-required", createHtml);
        Assert.Contains("Execute every (minutes)", createHtml);
    }

    [Fact]
    public async Task Edit_and_delete_pages_show_the_selected_job()
    {
        using var client = factory.CreateClient();
        var name = $"Razor job {Guid.NewGuid():N}";
        var response = await client.PostAsJsonAsync("/api/jobs", new JobInput(name, 5));
        var job = await response.Content.ReadFromJsonAsync<JobDto>();
        Assert.NotNull(job);

        var editHtml = await (await client.GetAsync($"/Jobs/Edit/{job.Id}")).Content.ReadAsStringAsync();
        var deleteHtml = await (await client.GetAsync($"/Jobs/Delete/{job.Id}")).Content.ReadAsStringAsync();
        var jobsHtml = await (await client.GetAsync("/Jobs")).Content.ReadAsStringAsync();

        Assert.Contains(name, editHtml);
        Assert.Contains(name, deleteHtml);
        Assert.Contains("Existing execution history will be retained", deleteHtml);
        Assert.Contains("Next run (local)", jobsHtml);
        Assert.Contains("data-local-time=\"true\"", jobsHtml);
    }

    [Fact]
    public async Task Execution_dashboard_renders_empty_state()
    {
        using var client = factory.CreateClient();
        var html = await (await client.GetAsync("/Executions")).Content.ReadAsStringAsync();
        Assert.Contains("Job executions", html);
        Assert.Contains("No jobs have executed yet", html);
    }
}
