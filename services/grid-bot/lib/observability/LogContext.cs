namespace Grid.Bot.Observability;

using System;
using System.Collections.Generic;
using System.Diagnostics;

/// <summary>
/// Adds stable process and operation context to structured log records.
/// </summary>
public static class LogContext
{
    /// <summary>
    /// Adds common diagnostic fields without replacing application-provided values.
    /// </summary>
    public static void Enrich(IDictionary<string, object> record, string component)
    {
        record.TryAdd("host.name", Environment.MachineName);
        record.TryAdd("process.pid", Environment.ProcessId);
        record.TryAdd("component", component);

        if (Activity.Current is not { } activity)
            return;

        record.TryAdd("operation.name", activity.OperationName);

        var requestId = activity.GetBaggageItem("request.id")
            ?? activity.GetTagItem("request.id")?.ToString();
        if (!string.IsNullOrWhiteSpace(requestId))
            record.TryAdd("request.id", requestId);
    }
}
