using AzureJobScheduler.Web.Contracts;
using AzureJobScheduler.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AzureJobScheduler.Web.Pages.Jobs;

public sealed class DeleteModel(IJobService jobService) : PageModel
{
    public JobDto? Job { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        Job = await jobService.GetJobAsync(id, cancellationToken);
        return Job is null ? NotFound() : Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken cancellationToken) =>
        await jobService.DeleteJobAsync(id, cancellationToken) ? RedirectToPage("Index") : NotFound();
}
