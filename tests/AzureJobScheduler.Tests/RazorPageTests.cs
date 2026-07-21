using System.Net;
using System.Net.Http.Json;
using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Data;
using AzureJobScheduler.Web.Scheduling.AzureServiceBus;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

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
        Assert.Contains("Scheduler: TickerQ Core", jobsHtml);

        var createHtml = await (await client.GetAsync("/Jobs/Create")).Content.ReadAsStringAsync();
        Assert.Contains("Add background job", createHtml);
        Assert.Contains("data-val-required", createHtml);
        Assert.Contains("Execute every (minutes)", createHtml);
        Assert.Contains("Scheduler: TickerQ Core", createHtml);

        var privacyHtml = await (await client.GetAsync("/Privacy")).Content.ReadAsStringAsync();
        var errorHtml = await (await client.GetAsync("/Error")).Content.ReadAsStringAsync();
        Assert.Contains("Scheduler: TickerQ Core", privacyHtml);
        Assert.Contains("Scheduler: TickerQ Core", errorHtml);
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
        Assert.Contains("configured provider", jobsHtml);
        Assert.Contains("data-local-time=\"true\"", jobsHtml);
        Assert.Contains("Scheduler: TickerQ Core", editHtml);
        Assert.Contains("Scheduler: TickerQ Core", deleteHtml);
    }

    [Fact]
    public async Task Execution_dashboard_renders_empty_state()
    {
        using var client = factory.CreateClient();
        var html = await (await client.GetAsync("/Executions")).Content.ReadAsStringAsync();
        Assert.Contains("Job executions", html);
        Assert.Contains("No jobs have executed yet", html);
        Assert.Contains("Scheduler: TickerQ Core", html);
    }
}

public sealed class AzureHeaderTests(AzureHeaderFactory factory) : IClassFixture<AzureHeaderFactory>
{
    [Fact]
    public async Task Shared_layout_reports_Azure_Service_Bus()
    {
        using var client = factory.CreateClient();

        var html = await (await client.GetAsync("/Privacy")).Content.ReadAsStringAsync();

        Assert.Contains("Scheduler: Azure Service Bus", html);
    }
}

public sealed class AzureHeaderFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();
        builder.UseEnvironment("Testing");
        builder.UseSetting("Scheduling:Provider", "AzureServiceBus");
        builder.UseSetting("OpenTelemetry:Enabled", "false");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<SchedulerDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<SchedulerDbContext>>();
            services.RemoveAll<SchedulerDbContext>();
            services.AddDbContext<SchedulerDbContext>(options => options.UseSqlite(connection));

            var processorRegistration = services.Single(descriptor =>
                descriptor.ServiceType == typeof(IHostedService) &&
                descriptor.ImplementationType == typeof(AzureServiceBusJobProcessor));
            services.Remove(processorRegistration);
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
