namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    /// <summary>An external process was launched. Attributes: component, process_name.</summary>
    public static readonly EventId ProcessStarted = new(1600, nameof(ProcessStarted));

    /// <summary>An external process exited. Attributes: component, process_name, exit_code, duration_ms.</summary>
    public static readonly EventId ProcessExited = new(1601, nameof(ProcessExited));

    /// <summary>An external process was terminated. Attributes: component, process_name, reason.</summary>
    public static readonly EventId ProcessTerminated = new(1602, nameof(ProcessTerminated));
}
