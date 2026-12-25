namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    // Existing component event IDs retained for backwards-compatible queries.
    /// <summary>An HTTP request completed. Attributes: http.method, http.route, http.status_code, duration_ms, outcome.</summary>
    public static readonly EventId HttpRequestCompleted = new(1000, nameof(HttpRequestCompleted));
    /// <summary>An HTTP request failed. Attributes: http.method, http.route, http.status_code, exception_type, duration_ms.</summary>
    public static readonly EventId HttpRequestFailed = new(1001, nameof(HttpRequestFailed));
    /// <summary>An unhandled HTTP exception occurred. Attributes: http.method, http.route, exception_type.</summary>
    public static readonly EventId UnhandledException = new(1002, nameof(UnhandledException));
}
