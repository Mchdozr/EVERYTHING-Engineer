using System.Diagnostics.Metrics;

namespace EstokDemo.Infrastructure.Telemetry;

public static class GlastokMetrics
{
    public const string MeterName = "EstokDemo";

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static long _telegramOutboxPending;
    private static long _circuitBreaks;

    public static readonly Counter<long> Http429 = Meter.CreateCounter<long>("estok.http.429");
    public static readonly Counter<long> Http5xx = Meter.CreateCounter<long>("estok.http.5xx");
    public static readonly Counter<long> CircuitBreaks = Meter.CreateCounter<long>("estok.http.circuit_breaks");

    static GlastokMetrics()
    {
        Meter.CreateObservableGauge("estok.telegram.outbox.pending", () => Interlocked.Read(ref _telegramOutboxPending));
        Meter.CreateObservableGauge("estok.http.circuit_open_events", () => Interlocked.Read(ref _circuitBreaks));
    }

    public static void SetTelegramOutboxBacklog(int pending)
        => Interlocked.Exchange(ref _telegramOutboxPending, pending);

    public static void RecordCircuitBreak()
    {
        Interlocked.Increment(ref _circuitBreaks);
        CircuitBreaks.Add(1);
    }
}
