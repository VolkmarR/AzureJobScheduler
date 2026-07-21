using AzureJobScheduler.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AzureJobScheduler.Web.Pages.Jobs;

public sealed class EditModel(IJobService jobService) : PageModel
{
    [BindProperty]
    public JobFormModel Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobService.GetJobAsync(id, cancellationToken);
        if (job is null)
        {
            return NotFound();
        }

        Input = new JobFormModel
        {
            Name = job.Name,
            IntervalMinutes = job.IntervalMinutes
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var job = await jobService.UpdateJobAsync(id, Input.ToInput(), cancellationToken);
            return job is null ? NotFound() : RedirectToPage("Index");
        }
        catch (DuplicateJobNameException exception)
        {
            ModelState.AddModelError("Input.Name", exception.Message);
        }
        catch (JobValidationException exception)
        {
            ModelState.AddJobValidationErrors(exception);
        }
        catch (JobConcurrencyException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
        }

        return Page();
    }
}
