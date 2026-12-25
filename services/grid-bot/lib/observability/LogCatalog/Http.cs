namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    // Existing component event IDs retained for backwards-compatible queries.
    /// <summary>Catalog event for <c>HttpRequestCompleted</c>.</summary>
    public static readonly EventId HttpRequestCompleted = new(1000, nameof(HttpRequestCompleted));
    /// <summary>Catalog event for <c>HttpRequestFailed</c>.</summary>
    public static readonly EventId HttpRequestFailed = new(1001, nameof(HttpRequestFailed));
    /// <summary>Catalog event for <c>UnhandledException</c>.</summary>
    public static readonly EventId UnhandledException = new(1002, nameof(UnhandledException));
}
