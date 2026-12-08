using System.Diagnostics;
using EstokDemo.Infrastructure.Telemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace EstokDemo.API.Telemetry;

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
                        RedactUrl(activity, request.Path.Value, request.QueryString.HasValue);
                    };
                });
                tracing.AddHttpClientInstrumentation(options =>
                {
                    options.FilterHttpRequestMessage = request =>
                        !IsTelegramHost(request.RequestUri);
                    options.EnrichWithHttpRequestMessage = (activity, request) =>
                    {
                        if (request.RequestUri is { } uri)
                            activity.SetTag("url.full", $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}");
                    };
                });
                tracing.AddEntityFrameworkCoreInstrumentation(options =>
                {
                    // 1.10+: SQL metni (db.query.text) semantik kurallarla varsayılan olarak toplanır;
                    // eski SetDbStatementForText seçeneği kaldırıldı.
                    options.EnrichWithIDbCommand = (_, _) =>
                    {
                        // SQL parameter values are not copied onto the activity.
                    };
                });
            })
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation();
                metrics.AddHttpClientInstrumentation();
                metrics.AddRuntimeInstrumentation();
                metrics.AddMeter(GlastokMetrics.MeterName);
                metrics.AddPrometheusExporter();
            });
    }

    public static void UseHttpErrorMetrics(WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            await next();
            var status = context.Response.StatusCode;
            if (status == StatusCodes.Status429TooManyRequests)
                GlastokMetrics.Http429.Add(1);
            else if (status >= 500)
                GlastokMetrics.Http5xx.Add(1);
        });
    }

    public static void MapMetricsEndpoint(WebApplication app)
    {
        if (!IsMetricsEnabled(app))
            return;

        app.MapPrometheusScrapingEndpoint("/metrics");
    }

    private static bool IsMetricsEnabled(WebApplication app)
        => string.Equals(Environment.GetEnvironmentVariable("ENABLE_METRICS"), "true", StringComparison.OrdinalIgnoreCase)
           || app.Configuration.GetValue("Observability:EnableMetrics", false);

    private static bool IsTelegramHost(Uri? uri)
        => uri?.Host.Contains("telegram", StringComparison.OrdinalIgnoreCase) == true
           || (uri?.AbsolutePath.Contains("/bot", StringComparison.OrdinalIgnoreCase) ?? false);

    private static void RedactUrl(Activity activity, string? path, bool hasQuery)
    {
        activity.SetTag("url.path", path);
        if (hasQuery)
            activity.SetTag("url.query", "redacted");
    }
}
