namespace AzureJobScheduler.Web.Services;

public sealed class JobValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("The job input is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class DuplicateJobNameException(string name)
    : Exception($"An active job named '{name}' already exists.");

public sealed class JobConcurrencyException : Exception
{
    public JobConcurrencyException(Exception innerException)
        : base("The job was changed by another operation. Reload it and try again.", innerException)
    {
    }

    public JobConcurrencyException(Guid jobId, Exception innerException)
        : base($"Job '{jobId}' was changed by another operation. Reload it and try again.", innerException)
    {
    }
}
