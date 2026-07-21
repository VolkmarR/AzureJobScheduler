using AzureJobScheduler.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AzureJobScheduler.Web.Pages.Jobs;

public sealed class CreateModel(IJobService jobService) : PageModel
{
    [BindProperty]
    public JobFormModel Input { get; set; } = new();

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await jobService.CreateJobAsync(Input.ToInput(), cancellationToken);
            return RedirectToPage("Index");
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
