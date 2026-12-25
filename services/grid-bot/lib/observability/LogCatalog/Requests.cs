namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    /// <summary>A request or interaction was received. Attributes: request_type, request_id.</summary>
    public static readonly EventId RequestReceived = new(1250, nameof(RequestReceived));

    /// <summary>A request or interaction completed. Attributes: request_id, outcome, duration_ms.</summary>
    public static readonly EventId RequestCompleted = new(1251, nameof(RequestCompleted));

    /// <summary>A request or interaction was rejected. Attributes: request_id, reason.</summary>
    public static readonly EventId RequestRejected = new(1252, nameof(RequestRejected));

    /// <summary>A request or interaction timed out. Attributes: request_id, timeout_ms.</summary>
    public static readonly EventId RequestTimedOut = new(1253, nameof(RequestTimedOut));
}
