using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace AzureJobScheduler.Web.Observability;

public static class OpenTelemetryExtensions
{
    private const string ServiceBusActivitySource = "Azure.Messaging.ServiceBus";
    private const string ServiceBusMessageActivitySource = "Azure.Messaging.ServiceBus.Message";

    public static WebApplicationBuilder AddSchedulerOpenTelemetry(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration
            .GetSection(OpenTelemetryOptions.SectionName)
            .Get<OpenTelemetryOptions>() ?? new OpenTelemetryOptions();

        if (!options.Enabled)
        {
            return builder;
        }

        if (string.IsNullOrWhiteSpace(options.ServiceName))
        {
            throw new InvalidOperationException("OpenTelemetry:ServiceName must be configured.");
        }

        if (!Uri.TryCreate(options.OtlpEndpoint, UriKind.Absolute, out var otlpEndpoint))
        {
            throw new InvalidOperationException("OpenTelemetry:OtlpEndpoint must be an absolute URI.");
        }

        // The Azure SDK currently protects ActivitySource-based Service Bus tracing behind this switch.
        AppContext.SetSwitch("Azure.Experimental.EnableActivitySource", true);

        var resourceBuilder = ResourceBuilder.CreateDefault().AddService(options.ServiceName);

        builder.Services
            .AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(options.ServiceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddEntityFrameworkCoreInstrumentation()
                .AddSource(ServiceBusActivitySource, ServiceBusMessageActivitySource)
                .AddOtlpExporter(exporter => exporter.Endpoint = otlpEndpoint));

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
            logging.ParseStateValues = true;
            logging.SetResourceBuilder(resourceBuilder);
            logging.AddOtlpExporter(exporter => exporter.Endpoint = otlpEndpoint);
        });

        return builder;
    }
}
