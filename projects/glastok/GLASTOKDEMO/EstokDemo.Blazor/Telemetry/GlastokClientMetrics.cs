using System.Diagnostics.Metrics;

namespace EstokDemo.Blazor.Telemetry;

public static class GlastokClientMetrics
{
    public const string MeterName = "EstokDemo.Blazor";

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    public static readonly Counter<long> CircuitBreaks = Meter.CreateCounter<long>("estok.http.circuit_breaks");

    public static void RecordCircuitBreak() => CircuitBreaks.Add(1);
}
