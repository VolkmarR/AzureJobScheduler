using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AzureJobScheduler.Web.Pages.Executions;

public sealed class IndexModel(IJobService jobService) : PageModel
{
    public IReadOnlyList<JobExecutionDto> Executions { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        Executions = await jobService.ListExecutionsAsync(cancellationToken);
}
