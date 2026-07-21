using AzureJobScheduler.Web.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AzureJobScheduler.Web.Pages.Jobs;

internal static class JobValidationExtensions
{
    public static void AddJobValidationErrors(
        this ModelStateDictionary modelState,
        JobValidationException exception)
    {
        foreach (var (key, messages) in exception.Errors)
        {
            var modelStateKey = key switch
            {
                "name" => $"Input.{nameof(JobFormModel.Name)}",
                "intervalMinutes" => $"Input.{nameof(JobFormModel.IntervalMinutes)}",
                _ => string.Empty
            };

            foreach (var message in messages)
            {
                modelState.AddModelError(modelStateKey, message);
            }
        }
    }
}
