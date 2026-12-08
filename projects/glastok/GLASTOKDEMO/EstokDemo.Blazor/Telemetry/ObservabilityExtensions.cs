using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace EstokDemo.Blazor.Telemetry;

public static class ObservabilityExtensions
{
    public static void AddObservability(WebApplicationBuilder builder)
    {
        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing =>
            {
                tracing.AddAspNetCoreInstrumentation(options =>
                {
                    options.Filter = context =>
                        !context.Request.Path.StartsWithSegments("/metrics")
                        && !context.Request.Path.StartsWithSegments("/health");
                    options.EnrichWithHttpRequest = (activity, request) =>
                    {
                        activity.SetTag("url.path", request.Path.Value);
                        if (request.QueryString.HasValue)
                            activity.SetTag("url.query", "redacted");
                    };
                });
                tracing.AddHttpClientInstrumentation(options =>
                {
                    options.FilterHttpRequestMessage = request =>
                    {
                        var host = request.RequestUri?.Host;
                        return host is null
                            || !host.Contains("telegram", StringComparison.OrdinalIgnoreCase);
                    };
                    options.EnrichWithHttpRequestMessage = (activity, request) =>
                    {
                        if (request.RequestUri is { } uri)
                            activity.SetTag("url.full", $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}");
                    };
                });
            })
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation();
                metrics.AddHttpClientInstrumentation();
                metrics.AddRuntimeInstrumentation();
                metrics.AddMeter(GlastokClientMetrics.MeterName);
                metrics.AddPrometheusExporter();
            });
    }

    public static void MapMetricsEndpoint(WebApplication app)
    {
        var enabled = string.Equals(
                          Environment.GetEnvironmentVariable("ENABLE_METRICS"),
                          "true",
                          StringComparison.OrdinalIgnoreCase)
                      || app.Configuration.GetValue("Observability:EnableMetrics", false);
        if (!enabled)
            return;

        app.MapPrometheusScrapingEndpoint("/metrics");
    }
}
