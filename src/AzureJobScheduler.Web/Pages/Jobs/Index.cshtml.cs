using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AzureJobScheduler.Web.Pages.Jobs;

public sealed class IndexModel(IJobService jobService) : PageModel
{
    public IReadOnlyList<JobDto> Jobs { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        Jobs = await jobService.ListJobsAsync(cancellationToken);
}
