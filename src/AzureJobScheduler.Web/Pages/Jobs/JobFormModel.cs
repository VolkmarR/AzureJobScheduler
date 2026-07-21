using System.ComponentModel.DataAnnotations;
using AzureJobScheduler.Web.Contracts;

namespace AzureJobScheduler.Web.Pages.Jobs;

public sealed class JobFormModel
{
    [Required]
    [StringLength(JobConstraints.MaximumNameLength)]
    [Display(Name = "Job name")]
    public string Name { get; set; } = string.Empty;

    [Range(JobConstraints.MinimumIntervalMinutes, JobConstraints.MaximumIntervalMinutes)]
    [Display(Name = "Execute every (minutes)")]
    public int IntervalMinutes { get; set; } = JobConstraints.MinimumIntervalMinutes;

    public JobInput ToInput() => new(Name, IntervalMinutes);
}
