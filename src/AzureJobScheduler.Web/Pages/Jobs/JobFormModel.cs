using System.ComponentModel.DataAnnotations;
using AzureJobScheduler.Web.Contracts;

namespace AzureJobScheduler.Web.Pages.Jobs;

public sealed class JobFormModel
{
    [Required]
    [StringLength(100)]
    [Display(Name = "Job name")]
    public string Name { get; set; } = string.Empty;

    [Range(1, 525_600)]
    [Display(Name = "Execute every (minutes)")]
    public int IntervalMinutes { get; set; } = 1;

    public JobInput ToInput() => new(Name, IntervalMinutes);
}
