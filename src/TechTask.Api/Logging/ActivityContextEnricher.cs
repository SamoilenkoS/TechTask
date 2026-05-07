using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace TechTask.Api.Logging;

/// <summary>
/// Adds W3C distributed-tracing identifiers from <see cref="Activity.Current"/> to every log event:
/// <list type="bullet">
///   <item><c>TraceId</c> — the trace identifier shared by all spans in the same logical operation,
///         used to correlate logs across services.</item>
///   <item><c>SpanId</c> — the identifier of the specific span (unit of work) currently executing,
///         used to pinpoint which step within a trace a log line came from.</item>
/// </list>
/// ASP.NET Core starts a root activity per request automatically, so both ids flow into all logs
/// without per-call wiring. When <see cref="Activity.Current"/> is null (e.g. background work outside
/// a request), the enricher is a no-op.
/// </summary>
public sealed class ActivityContextEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var activity = Activity.Current;
        if (activity is null) return;

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("TraceId", activity.TraceId.ToString()));
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("SpanId", activity.SpanId.ToString()));
    }
}
