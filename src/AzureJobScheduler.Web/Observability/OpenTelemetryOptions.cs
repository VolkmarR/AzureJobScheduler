namespace AzureJobScheduler.Web.Observability;

public sealed class OpenTelemetryOptions
{
    public const string SectionName = "OpenTelemetry";

    public bool Enabled { get; init; } = true;

    public string ServiceName { get; init; } = "AzureJobScheduler.Web";

    public string OtlpEndpoint { get; init; } = "http://localhost:4317";
}
