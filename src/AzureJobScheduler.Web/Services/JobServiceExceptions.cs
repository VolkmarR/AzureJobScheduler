namespace AzureJobScheduler.Web.Services;

public sealed class JobValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("The job input is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class DuplicateJobNameException(string name)
    : Exception($"An active job named '{name}' already exists.");
