using CagDemo.Infrastructure;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace CagDemo.Extensions;

public static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        string endpoint = builder.Configuration["Observability:OtlpEndpoint"] ?? "http://localhost:18889";
        Uri otlpUri = new(endpoint);

        // Expose the shared ActivitySource so consumers (e.g. the failover pipeline) can
        // inject it for tracing instead of reaching for the static Telemetry class.
        builder.Services.AddSingleton(Telemetry.ActivitySource);

        builder.Services
            .AddOpenTelemetry()
            .ConfigureResource(r => r.AddService("CagDemo"))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSource(Telemetry.ActivitySourceName)
                .AddSource("Microsoft.Extensions.AI")
                .AddOtlpExporter(o => o.Endpoint = otlpUri))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddMeter(Telemetry.MeterName)
                .AddMeter("Microsoft.Extensions.AI")
                .AddOtlpExporter(o => o.Endpoint = otlpUri));

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeScopes = true;
            logging.IncludeFormattedMessage = true;
            logging.AddOtlpExporter(o => o.Endpoint = otlpUri);
        });

        return builder;
    }
}
