using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AzureJobScheduler.Web.Pages.Executions;

public sealed class IndexModel(IJobService jobService) : PageModel
{
    public JobExecutionPage ExecutionPage { get; private set; } =
        new([], 1, ExecutionPaging.DefaultPageSize, false, false);

    public async Task<IActionResult> OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            return BadRequest();
        }

        ExecutionPage = await jobService.ListExecutionsAsync(
            page,
            ExecutionPaging.DefaultPageSize,
            cancellationToken);
        return Page();
    }
}
